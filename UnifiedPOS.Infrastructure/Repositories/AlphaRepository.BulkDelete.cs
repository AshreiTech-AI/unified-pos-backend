using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Domain.Entities;

namespace UnifiedPOS.Infrastructure.Repositories;

public sealed partial class AlphaRepository
{
    public async Task<HashSet<Guid>> UsedProductIdsAsync(Guid[] productIds, CancellationToken ct)
    {
        var used = (await context.Set<SaleLine>().Where(x => productIds.Contains(x.ProductId)).Select(x => x.ProductId).Distinct().ToListAsync(ct)).ToHashSet();
        used.UnionWith(await context.Set<CheckoutDraftLine>().Where(x => productIds.Contains(x.ProductId)).Select(x => x.ProductId).Distinct().ToListAsync(ct));
        used.UnionWith(await context.Set<CartLine>().Where(x => productIds.Contains(x.ProductId)).Select(x => x.ProductId).Distinct().ToListAsync(ct));
        used.UnionWith(await context.Set<AlphaRefundLine>().Where(x => productIds.Contains(x.ProductId)).Select(x => x.ProductId).Distinct().ToListAsync(ct));
        used.UnionWith(await context.Set<DiscountReference>().Where(x => x.ProductId != null && productIds.Contains(x.ProductId.Value)).Select(x => x.ProductId!.Value).Distinct().ToListAsync(ct));
        return used;
    }

    public async Task<HashSet<Guid>> UsedCategoryIdsAsync(Guid organizationId, CancellationToken ct)
    {
        var used = (await context.Set<Product>().Where(x => x.OrganizationId == organizationId).Select(x => x.CategoryId).Distinct().ToListAsync(ct)).ToHashSet();
        used.UnionWith(await context.Set<DiscountReference>().Where(x => x.OrganizationId == organizationId && x.CategoryId != null).Select(x => x.CategoryId!.Value).Distinct().ToListAsync(ct));
        return used;
    }
}
