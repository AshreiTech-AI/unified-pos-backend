using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.CatalogAdditionsDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    public const string WarehouseReceiptReason = "received";
    public const string TransferReason = "transfer";
    public const string CountReason = "count";
    public const string ReturnReason = "return";

    public async Task<ResponseMessage> WarehouseStockAsync(Guid organizationId, Guid[]? productIds, Pagination page, CancellationToken ct)
    {
        await WarehouseScopeAsync(organizationId, ct);
        var search = string.IsNullOrWhiteSpace(page.SearchString) ? null : page.SearchString.Trim();
        return ResponseMessage.Ok(await Repository.WarehouseStockAsync(organizationId, search, productIds, page, ct));
    }

    public async Task<ResponseMessage> WarehouseOverviewAsync(Guid organizationId, string? show, Pagination page, CancellationToken ct)
    {
        await WarehouseScopeAsync(organizationId, ct);
        var filter = string.IsNullOrWhiteSpace(show) ? "all" : show.Trim().ToLowerInvariant();
        if (filter is not ("all" or "unassigned" or "empty")) throw PosException.Invalid("show must be all, unassigned or empty.");
        var search = string.IsNullOrWhiteSpace(page.SearchString) ? null : page.SearchString.Trim();
        return ResponseMessage.Ok(await Repository.WarehouseOverviewAsync(organizationId, search, filter, page, ct));
    }

    public async Task<ResponseMessage> TransfersAsync(Guid organizationId, Pagination page, CancellationToken ct)
    {
        Guid? storeId = null;
        if (request.Role == UserRole.Manager)
        {
            storeId = await SelectedStoreAsync(ct);
            await StoreScopeAsync(organizationId, storeId.Value, false, ct);
        }
        else await WarehouseScopeAsync(organizationId, ct);
        return ResponseMessage.Ok(await Repository.TransfersAsync(organizationId, storeId, page, ct));
    }

    public Task<ResponseMessage> ReceiveIntoWarehouseAsync(Guid organizationId, WarehouseReceiptInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Warehouse.Receive", key, new { organizationId, model }, async () =>
    {
        await WarehouseScopeAsync(organizationId, ct);
        var product = await StockProductAsync(organizationId, model.ProductId, ct);
        var note = TrimNote(model.Note);
        if (model.Quantity is < 1 or > UnifiedPOS.Application.DTOs.InsightsDTO.MaximumStockDelta) throw PosException.Invalid("Quantity must be 1–1,000,000.");
        var allocations = model.Allocations ?? [];
        if (allocations.Any(x => x == null || x.Quantity < 1) || allocations.Select(x => x.StoreId).Distinct().Count() != allocations.Length)
            throw PosException.Invalid("List each store once with a quantity of at least 1.");
        if (allocations.Sum(x => (long)x.Quantity) > model.Quantity) throw PosException.Invalid("Store quantities cannot exceed the received quantity.");
        var stock = await WarehouseRowAsync(organizationId, product.Id, ct);
        MoveWarehouse(stock, model.Quantity, WarehouseReceiptReason, note, null);
        foreach (var allocation in allocations)
            await TransferToStoreAsync(stock, product, allocation.StoreId, allocation.Quantity, note, ct);
        AuditOrganization(organizationId, "Alpha.Warehouse.Received", product.Id);
        return new WarehouseBalanceView(product.Id, stock.Quantity);
    }, ct);

    public Task<ResponseMessage> TransferStockAsync(Guid organizationId, TransferInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Warehouse.Transfer", key, new { organizationId, model }, async () =>
    {
        await WarehouseScopeAsync(organizationId, ct);
        var lines = model.Lines ?? [];
        if (lines.Length is < 1 or > 500 || lines.Any(x => x == null || x.Quantity < 1) || lines.Select(x => (x.StoreId, x.ProductId)).Distinct().Count() != lines.Length)
            throw PosException.Invalid("Send 1–500 lines, one per store and product, each with a quantity of at least 1.");
        var note = TrimNote(model.Note);
        var balances = new List<WarehouseBalanceView>();
        foreach (var group in lines.GroupBy(x => x.ProductId).OrderBy(x => x.Key))
        {
            var product = await StockProductAsync(organizationId, group.Key, ct);
            var stock = await WarehouseRowAsync(organizationId, product.Id, ct);
            if (group.Sum(x => (long)x.Quantity) > stock.Quantity)
                throw PosException.Conflict($"Only {stock.Quantity} of {product.Name} is in the warehouse.");
            foreach (var line in group) await TransferToStoreAsync(stock, product, line.StoreId, line.Quantity, note, ct);
            AuditOrganization(organizationId, "Alpha.Warehouse.Transferred", product.Id);
            balances.Add(new WarehouseBalanceView(product.Id, stock.Quantity));
        }
        return balances.ToArray();
    }, ct);

    public Task<ResponseMessage> CountStockAsync(Guid organizationId, WarehouseCountInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Warehouse.Count", key, new { organizationId, model }, async () =>
    {
        await WarehouseScopeAsync(organizationId, ct);
        var product = await StockProductAsync(organizationId, model.ProductId, ct);
        var note = TrimNote(model.Note);
        if (model.Quantity is < 0 or > UnifiedPOS.Application.DTOs.InsightsDTO.MaximumStockDelta) throw PosException.Invalid("Quantity must be 0–1,000,000.");
        var warehouse = await WarehouseRowAsync(organizationId, product.Id, ct);
        if (model.StoreId is { } storeId)
        {
            var store = await Repository.FindAsync<Location>(x => x.Id == storeId && x.OrganizationId == organizationId && x.IsActive, ct)
                ?? throw PosException.Invalid("Choose an active store of this organization.");
            var stock = await StockRowAsync(store.Id, product.Id, ct);
            if (model.Quantity != stock.Quantity) AddStoreStock(organizationId, stock, model.Quantity - stock.Quantity, CountReason, note, null);
        }
        else if (model.Quantity != warehouse.Quantity) MoveWarehouse(warehouse, model.Quantity - warehouse.Quantity, CountReason, note, null);
        AuditOrganization(organizationId, "Alpha.Warehouse.Counted", product.Id);
        return new WarehouseBalanceView(product.Id, warehouse.Quantity);
    }, ct);

    public Task<ResponseMessage> ReturnStockAsync(Guid organizationId, WarehouseReturnInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Warehouse.Return", key, new { organizationId, model }, async () =>
    {
        await WarehouseScopeAsync(organizationId, ct);
        var product = await StockProductAsync(organizationId, model.ProductId, ct);
        var note = TrimNote(model.Note);
        if (model.Quantity is < 1 or > UnifiedPOS.Application.DTOs.InsightsDTO.MaximumStockDelta) throw PosException.Invalid("Quantity must be 1–1,000,000.");
        var store = await Repository.FindAsync<Location>(x => x.Id == model.StoreId && x.OrganizationId == organizationId && x.IsActive, ct)
            ?? throw PosException.Invalid("Choose an active store of this organization.");
        var stock = await StockRowAsync(store.Id, product.Id, ct);
        if (model.Quantity > stock.Quantity) throw PosException.Conflict($"{store.Name} has only {stock.Quantity:0.###} of {product.Name}.");
        var warehouse = await WarehouseRowAsync(organizationId, product.Id, ct);
        AddStoreStock(organizationId, stock, -model.Quantity, ReturnReason, note, null);
        MoveWarehouse(warehouse, model.Quantity, ReturnReason, note, store.Id);
        AuditOrganization(organizationId, "Alpha.Warehouse.Returned", product.Id);
        return new WarehouseBalanceView(product.Id, warehouse.Quantity);
    }, ct);

    private async Task TransferToStoreAsync(WarehouseStock warehouse, Product product, Guid storeId, int quantity, string note, CancellationToken ct)
    {
        var store = await Repository.FindAsync<Location>(x => x.Id == storeId && x.OrganizationId == warehouse.OrganizationId && x.IsActive, ct)
            ?? throw PosException.Invalid("Each store must be an active store of this organization.");
        MoveWarehouse(warehouse, -quantity, TransferReason, note, store.Id);
        var stock = await StockRowAsync(store.Id, product.Id, ct);
        AddStoreStock(warehouse.OrganizationId, stock, quantity, TransferReason, note, null);
    }

    private void MoveWarehouse(WarehouseStock stock, int delta, string reason, string note, Guid? storeId)
    {
        stock.Quantity = checked(stock.Quantity + delta);
        stock.ModifiedOn = DateTime.UtcNow;
        Repository.Add(new WarehouseMovement { OrganizationId = stock.OrganizationId, ProductId = stock.ProductId, QuantityDelta = delta,
            ResultingOnHand = stock.Quantity, Reason = reason, Note = note, ActorId = ActorId, StoreId = storeId });
    }

    private async Task<WarehouseStock> WarehouseRowAsync(Guid organizationId, Guid productId, CancellationToken ct)
    {
        var stock = await Repository.FindAsync<WarehouseStock>(x => x.OrganizationId == organizationId && x.ProductId == productId, ct);
        if (stock != null) return stock;
        stock = new WarehouseStock { OrganizationId = organizationId, ProductId = productId };
        Repository.Add(stock);
        return stock;
    }

    private void AddStoreStock(Guid organizationId, StoreStock stock, decimal delta, string reason, string note, Guid? draftId)
    {
        stock.Quantity += delta;
        stock.ModifiedOn = DateTime.UtcNow;
        Repository.Add(new StockMovement { OrganizationId = organizationId, StoreId = stock.LocationId, ProductId = stock.ProductId, QuantityDelta = delta,
            ResultingOnHand = stock.Quantity, Reason = reason, Note = note, ActorId = ActorId, DraftId = draftId });
    }

    private async Task WarehouseScopeAsync(Guid organizationId, CancellationToken ct)
    {
        if (!Platform && !OrganizationAdmin) throw PosException.Forbidden();
        await OrganizationScopeAsync(organizationId, ct);
    }

    private static string TrimNote(string? value)
    {
        var note = value?.Trim() ?? "";
        return note.Length > 500 ? throw PosException.Invalid("Note must be at most 500 characters.") : note;
    }
}
