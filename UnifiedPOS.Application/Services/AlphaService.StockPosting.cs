using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    public const string RestockDisposition = "restock";
    public const string DiscardDisposition = "discard";

    // Deducts every sold product inside the completion transaction. A store sells only what it holds:
    // a product with no stock row is not in the store, and stock never goes negative.
    private async Task PostSaleStockAsync(CheckoutDraft draft, CancellationToken ct)
    {
        var sold = draft.Lines.GroupBy(x => x.ProductId).ToDictionary(x => x.Key, x => (Quantity: x.Sum(l => l.Quantity), x.First().Name));
        var productIds = sold.Keys.ToArray();
        var rows = await Repository.TrackedListAsync<StoreStock>(x => x.LocationId == draft.StoreId && productIds.Contains(x.ProductId), ct);
        var held = rows.ToDictionary(x => x.ProductId, x => x.Quantity);
        var shortages = sold.Where(x => held.GetValueOrDefault(x.Key) < x.Value.Quantity)
            .Select(x => $"{x.Value.Name}: {x.Value.Quantity} requested, {Math.Max(0, held.GetValueOrDefault(x.Key)):0.##} in stock").ToArray();
        if (shortages.Length > 0) throw PosException.Conflict("Insufficient stock. " + string.Join("; ", shortages) + ".");
        foreach (var stock in rows.OrderBy(x => x.ProductId))
            AddStoreStock(draft.OrganizationId, stock, -sold[stock.ProductId].Quantity, SaleStockReason, "", draft.Id);
    }

    // Puts returned units back only for lines this sale actually took from stock, never more than it took.
    private async Task PostReturnStockAsync(CheckoutDraft sale, string kind, IReadOnlyList<(CheckoutDraftLine Line, int Quantity)> lines,
        IReadOnlyDictionary<Guid, string?> dispositions, CancellationToken ct)
    {
        var movements = await Repository.ListAsync<StockMovement, StockMovement>(x => x.DraftId == sale.Id, x => x, 1000, ct);
        if (movements.Count == 0) return;
        var outstanding = movements.GroupBy(x => x.ProductId).ToDictionary(x => x.Key, x => -x.Sum(m => m.QuantityDelta));
        foreach (var group in lines.GroupBy(x => x.Line.ProductId).OrderBy(x => x.Key))
        {
            if (outstanding.GetValueOrDefault(group.Key) <= 0) continue;
            var restock = 0;
            foreach (var (line, quantity) in group)
            {
                var disposition = kind == VoidKind ? RestockDisposition : dispositions.GetValueOrDefault(line.Id);
                if (disposition is not (RestockDisposition or DiscardDisposition))
                    throw PosException.Invalid($"Choose restock or discard for {line.Name}.");
                if (disposition == RestockDisposition) restock += quantity;
            }
            var returned = Math.Min(restock, outstanding[group.Key]);
            if (returned <= 0) continue;
            var stock = await StockRowAsync(sale.StoreId, group.Key, ct);
            AddStoreStock(sale.OrganizationId, stock, returned, kind == VoidKind ? VoidStockReason : RefundStockReason, "", sale.Id);
        }
    }
}
