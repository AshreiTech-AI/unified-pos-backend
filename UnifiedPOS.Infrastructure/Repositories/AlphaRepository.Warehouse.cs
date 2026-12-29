using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Loyalty.Entities;
using static UnifiedPOS.Application.DTOs.CatalogAdditionsDTO;

namespace UnifiedPOS.Infrastructure.Repositories;

public sealed partial class AlphaRepository
{
    public Task<List<Guid>> LoyaltyMemberIdsAsync(Guid[] customerIds, CancellationToken ct) =>
        context.Set<LoyaltyMember>().AsNoTracking().Where(x => customerIds.Contains(x.CustomerId)).Select(x => x.CustomerId).ToListAsync(ct);

    public async Task<DataListResponse<WarehouseStockView>> WarehouseStockAsync(Guid organizationId, string? search, Pagination page, CancellationToken ct)
    {
        var query = from stock in context.Set<WarehouseStock>().AsNoTracking()
                    join product in context.Set<Product>() on stock.ProductId equals product.Id
                    where stock.OrganizationId == organizationId && (search == null || product.Name.Contains(search) || product.Sku.Contains(search))
                    select new { stock, product };
        var count = await query.CountAsync(ct);
        var items = await query.OrderBy(x => x.product.Name).ThenBy(x => x.product.Id).Skip((page.CurrentPage - 1) * page.PageSize).Take(page.PageSize)
            .Select(x => new WarehouseStockView(x.product.Id, x.product.Name, x.product.Sku, x.stock.Quantity, x.stock.ModifiedOn)).ToListAsync(ct);
        return new(items, count, page.CurrentPage, page.PageSize);
    }

    public async Task<DataListResponse<TransferView>> TransfersAsync(Guid organizationId, Guid? storeId, Pagination page, CancellationToken ct)
    {
        var query = from movement in context.Set<WarehouseMovement>().AsNoTracking()
                    join product in context.Set<Product>() on movement.ProductId equals product.Id
                    join store in context.Set<Location>() on movement.StoreId equals store.Id
                    where movement.OrganizationId == organizationId && (storeId == null || movement.StoreId == storeId)
                    select new { movement, product, store };
        var count = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.movement.CreatedOn).ThenBy(x => x.movement.Id).Skip((page.CurrentPage - 1) * page.PageSize).Take(page.PageSize)
            .Select(x => new TransferView(x.movement.Id, x.product.Id, x.product.Name, x.store.Id, x.store.Name, -x.movement.QuantityDelta, x.movement.Note, x.movement.CreatedOn)).ToListAsync(ct);
        return new(items, count, page.CurrentPage, page.PageSize);
    }
}
