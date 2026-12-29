using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.CatalogAdditionsDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    public Task<ResponseMessage> CreateCategoryAsync(Guid organizationId, CategoryInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Category.Create", key, new { organizationId, model }, async () =>
    {
        if (request.Role == UserRole.Cashier) throw PosException.Forbidden();
        await CatalogReadScopeAsync(organizationId, null, ct);
        var name = await UniqueCategoryNameAsync(organizationId, model.Name, Guid.Empty, ct);
        var category = new Category { OrganizationId = organizationId, Name = name };
        Repository.Add(category);
        AuditOrganization(organizationId, "Alpha.Category.Created", category.Id);
        return new CategoryView(category.Id, category.Name, category.Revision);
    }, ct);

    public Task<ResponseMessage> UpdateCategoryAsync(Guid id, CategoryUpdateInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Category.Update", key, new { id, model }, async () =>
    {
        var category = await ManagedCategoryAsync(id, model.ExpectedRevision, ct);
        category.Name = await UniqueCategoryNameAsync(category.OrganizationId, model.Name, category.Id, ct);
        category.Revision++;
        AuditOrganization(category.OrganizationId, "Alpha.Category.Updated", id);
        return new CategoryView(category.Id, category.Name, category.Revision);
    }, ct);

    public Task<ResponseMessage> DeleteCategoryAsync(Guid id, RevisionInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Category.Delete", key, new { id, model }, async () =>
    {
        var category = await ManagedCategoryAsync(id, model.ExpectedRevision, ct);
        if (await Repository.AnyAsync<Product>(x => x.CategoryId == id, ct)) throw PosException.Conflict("Products still use this category. Move them to another category first.");
        Repository.Remove(category);
        AuditOrganization(category.OrganizationId, "Alpha.Category.Deleted", id);
        return null;
    }, ct);

    // Renaming or deleting affects every store's catalog, so it stays with administrators.
    private async Task<Category> ManagedCategoryAsync(Guid id, long expectedRevision, CancellationToken ct)
    {
        if (!Platform && !OrganizationAdmin) throw PosException.Forbidden();
        var category = await Repository.FindAsync<Category>(x => x.Id == id, ct) ?? throw PosException.Missing();
        if (!Platform && category.OrganizationId != OrgId) throw PosException.Missing();
        await OrganizationScopeAsync(category.OrganizationId, ct);
        if (category.Revision != expectedRevision) throw PosException.Conflict("Category revision is stale. Reload before saving.");
        return category;
    }

    private async Task<string> UniqueCategoryNameAsync(Guid organizationId, string value, Guid exceptId, CancellationToken ct)
    {
        var name = value?.Trim() ?? "";
        if (name.Length is < 1 or > 100) throw PosException.Invalid("Category name must be 1–100 characters.");
        var upper = name.ToUpperInvariant();
        if (await Repository.AnyAsync<Category>(x => x.OrganizationId == organizationId && x.Id != exceptId && x.Name.ToUpper() == upper, ct))
            throw PosException.Conflict("A category with this name already exists.");
        return name;
    }
}
