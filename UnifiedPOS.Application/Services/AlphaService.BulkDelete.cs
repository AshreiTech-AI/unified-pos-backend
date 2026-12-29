using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using static UnifiedPOS.Application.DTOs.CatalogAdditionsDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    public Task<ResponseMessage> DeleteAllProductsAsync(Guid organizationId, string key, CancellationToken ct) => MutateAsync("Alpha.Product.DeleteAll", key, new { organizationId }, async () =>
    {
        if (!Platform && !OrganizationAdmin) throw PosException.Forbidden();
        await OrganizationScopeAsync(organizationId, ct);
        var products = await Repository.TrackedListAsync<Product>(x => x.OrganizationId == organizationId, ct);
        var removed = await RemoveUnusedProductsAsync(products, ct);
        AuditOrganization(organizationId, "Alpha.Product.DeletedAll", organizationId);
        // Counts are of sellable items, matching the product list.
        return new BulkDeleteView(removed.Count(x => !x.HasVariants), products.Count(x => !x.HasVariants) - removed.Count(x => !x.HasVariants));
    }, ct);

    public Task<ResponseMessage> DeleteAllCategoriesAsync(Guid organizationId, string key, CancellationToken ct) => MutateAsync("Alpha.Category.DeleteAll", key, new { organizationId }, async () =>
    {
        if (!Platform && !OrganizationAdmin) throw PosException.Forbidden();
        await OrganizationScopeAsync(organizationId, ct);
        var categories = await Repository.TrackedListAsync<Category>(x => x.OrganizationId == organizationId, ct);
        var used = await Repository.UsedCategoryIdsAsync(organizationId, ct);
        var unused = categories.Where(x => !used.Contains(x.Id)).ToList();
        foreach (var category in unused) Repository.Remove(category);
        AuditOrganization(organizationId, "Alpha.Category.DeletedAll", organizationId);
        return new BulkDeleteView(unused.Count, categories.Count - unused.Count);
    }, ct);

    // A product that was sold, is in a cart or is named by a discount stays, along with its
    // group. Everything else goes together with its stock records and store prices.
    private async Task<List<Product>> RemoveUnusedProductsAsync(IReadOnlyCollection<Product> products, CancellationToken ct)
    {
        var ids = products.Select(x => x.Id).ToArray();
        var kept = await Repository.UsedProductIdsAsync(ids, ct);
        kept.UnionWith(products.Where(x => x.SyncedOn.HasValue).Select(x => x.Id));
        for (var grew = true; grew;)
        {
            grew = false;
            foreach (var product in products.Where(x => kept.Contains(x.Id)))
            {
                if (product.ParentProductId is Guid parent) grew |= kept.Add(parent);
                if (product.MergedIntoId is Guid merged) grew |= kept.Add(merged);
            }
        }
        var removed = products.Where(x => !kept.Contains(x.Id)).ToList();
        var gone = removed.Select(x => x.Id).ToArray();
        foreach (var row in await Repository.TrackedListAsync<StoreStock>(x => gone.Contains(x.ProductId), ct)) Repository.Remove(row);
        foreach (var row in await Repository.TrackedListAsync<StockMovement>(x => gone.Contains(x.ProductId), ct)) Repository.Remove(row);
        foreach (var row in await Repository.TrackedListAsync<WarehouseStock>(x => gone.Contains(x.ProductId), ct)) Repository.Remove(row);
        foreach (var row in await Repository.TrackedListAsync<WarehouseMovement>(x => gone.Contains(x.ProductId), ct)) Repository.Remove(row);
        foreach (var row in await Repository.TrackedListAsync<StoreProductPrice>(x => gone.Contains(x.ProductId), ct)) Repository.Remove(row);
        foreach (var product in removed) Repository.Remove(product);
        return removed;
    }
}
