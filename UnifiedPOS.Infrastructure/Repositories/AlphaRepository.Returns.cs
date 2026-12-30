using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;

namespace UnifiedPOS.Infrastructure.Repositories;

public sealed partial class AlphaRepository
{
    public async Task<DataListResponse<AlphaReturnVoucher>> ReturnVouchersAsync(Guid organizationId, Guid? storeId, Pagination page, CancellationToken ct)
    {
        var query = context.Set<AlphaReturnVoucher>().AsNoTracking().Where(x => x.OrganizationId == organizationId && (storeId == null || x.StoreId == storeId));
        var count = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.CreatedOn).ThenBy(x => x.Id).Skip((page.CurrentPage - 1) * page.PageSize).Take(page.PageSize).ToListAsync(ct);
        return new(items, count, page.CurrentPage, page.PageSize);
    }
}
