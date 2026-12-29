using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using static UnifiedPOS.Application.DTOs.RefundRequestDTO;

namespace UnifiedPOS.Infrastructure.Repositories;

public sealed partial class AlphaRepository
{
    public async Task<DataListResponse<RefundRequestRecord>> RefundRequestsAsync(Guid organizationId, Guid? storeId, Guid? requestedById, string? status, Pagination page, CancellationToken ct)
    {
        var query = context.Set<AlphaRefundRequest>().AsNoTracking().Where(x => x.OrganizationId == organizationId
            && (storeId == null || x.StoreId == storeId) && (requestedById == null || x.RequestedById == requestedById) && (status == null || x.Status == status));
        var count = await query.CountAsync(ct);
        var requests = await query.OrderByDescending(x => x.CreatedOn).ThenBy(x => x.Id).Skip((page.CurrentPage - 1) * page.PageSize).Take(page.PageSize).ToListAsync(ct);
        var storeIds = requests.Select(x => x.StoreId).Distinct().ToArray();
        var userIds = requests.Select(x => x.RequestedById).Concat(requests.Where(x => x.DecidedById != null).Select(x => x.DecidedById!.Value)).Distinct().ToArray();
        var stores = await context.Set<Location>().AsNoTracking().Where(x => storeIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var users = await context.Set<User>().AsNoTracking().Where(x => userIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.DisplayName == "" ? x.UserName : x.DisplayName, ct);
        var items = requests.Select(x => new RefundRequestRecord(x, stores.GetValueOrDefault(x.StoreId, ""), users.GetValueOrDefault(x.RequestedById, ""),
            x.DecidedById is { } decider ? users.GetValueOrDefault(decider) : null)).ToList();
        return new(items, count, page.CurrentPage, page.PageSize);
    }
}
