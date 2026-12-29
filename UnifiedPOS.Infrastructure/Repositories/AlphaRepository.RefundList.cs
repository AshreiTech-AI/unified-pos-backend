using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using static UnifiedPOS.Application.DTOs.OperationsDTO;

namespace UnifiedPOS.Infrastructure.Repositories;

public sealed partial class AlphaRepository
{
    public async Task<DataListResponse<RefundListItemView>> RefundListAsync(Guid organizationId, Guid? storeId, DateTime? from, DateTime? to, bool exchangesOnly, Pagination page, CancellationToken ct)
    {
        var query = context.Set<AlphaRefund>().AsNoTracking().Where(x => x.OrganizationId == organizationId
            && (storeId == null || x.StoreId == storeId) && (from == null || x.CreatedOn >= from) && (to == null || x.CreatedOn < to)
            && (!exchangesOnly || context.Set<CheckoutDraft>().Any(s => s.ExchangeRefundId == x.Id && s.CompletedOn != null)));
        var count = await query.CountAsync(ct);
        var refunds = await query.OrderByDescending(x => x.CreatedOn).ThenBy(x => x.Id).Skip((page.CurrentPage - 1) * page.PageSize).Take(page.PageSize).ToListAsync(ct);

        var refundIds = refunds.Select(x => x.Id).ToArray();
        var saleIds = refunds.Select(x => x.SaleId).ToArray();
        var storeIds = refunds.Select(x => x.StoreId).Distinct().ToArray();
        var actorIds = refunds.Select(x => x.ActorId).Distinct().ToArray();
        var stores = await context.Set<Location>().AsNoTracking().Where(x => storeIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var actors = await context.Set<User>().AsNoTracking().Where(x => actorIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.DisplayName == "" ? x.UserName : x.DisplayName, ct);
        var sales = await context.Set<CheckoutDraft>().AsNoTracking().Where(x => saleIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => new { x.ReceiptNumber, x.CustomerName }, ct);
        var lines = (await context.Set<AlphaRefundLine>().AsNoTracking().Where(x => refundIds.Contains(x.RefundId)).ToListAsync(ct)).ToLookup(x => x.RefundId);
        var exchanges = (await context.Set<CheckoutDraft>().AsNoTracking().Include(x => x.Lines)
                .Where(x => x.ExchangeRefundId != null && refundIds.Contains(x.ExchangeRefundId.Value) && x.CompletedOn != null).ToListAsync(ct))
            .ToDictionary(x => x.ExchangeRefundId!.Value);

        var items = refunds.Select(x =>
        {
            var sale = sales.GetValueOrDefault(x.SaleId);
            var exchange = exchanges.GetValueOrDefault(x.Id);
            return new RefundListItemView(x.Id, x.Kind, x.StoreId, stores.GetValueOrDefault(x.StoreId, ""), x.SaleId, sale?.ReceiptNumber, x.ReceiptNumber,
                x.Currency, x.AmountCents, x.Method, x.Reason, actors.GetValueOrDefault(x.ActorId, ""), sale?.CustomerName, DateTime.SpecifyKind(x.CreatedOn, DateTimeKind.Utc),
                x.PointsReversed, x.PointsRestored, lines[x.Id].OrderBy(l => l.Name).Select(l => $"{l.Name} × {l.Quantity}").ToArray(),
                exchange?.Id, exchange?.ReceiptNumber, exchange?.TotalCents,
                exchange == null ? [] : exchange.Lines.OrderBy(l => l.Name).Select(l => $"{l.Name} × {l.Quantity}").ToArray());
        }).ToList();
        return new(items, count, page.CurrentPage, page.PageSize);
    }
}
