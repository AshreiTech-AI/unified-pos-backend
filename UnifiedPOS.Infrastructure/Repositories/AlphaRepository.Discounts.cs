using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Services;
using UnifiedPOS.Domain.Entities;
using static UnifiedPOS.Application.DTOs.DiscountDTO;

namespace UnifiedPOS.Infrastructure.Repositories;

public sealed partial class AlphaRepository
{
    public async Task<DataListResponse<DiscountSummary>> DiscountDirectoryAsync(Guid organizationId, Pagination page, CancellationToken ct)
    {
        var search = page.SearchString?.ToUpperInvariant();
        var query = from assignment in context.Set<DiscountOrganizationAssignment>().AsNoTracking()
                    join discount in context.Set<DiscountConfiguration>().AsNoTracking() on assignment.DiscountId equals discount.Id
                    where assignment.OrganizationId == organizationId && (search == null || discount.Name.ToUpper().Contains(search))
                    select new { assignment, discount };
        var count = await query.CountAsync(ct);
        var items = await query.OrderBy(x => x.discount.Name.ToUpper()).ThenBy(x => x.discount.Name).ThenBy(x => x.discount.Id)
            .Skip((page.CurrentPage - 1) * page.PageSize).Take(page.PageSize)
            .Select(x => new DiscountSummary(x.discount.Id, organizationId, x.discount.Name, x.discount.Type, x.discount.Currency,
                x.discount.State == DiscountEngine.ConfiguredState && x.assignment.State == DiscountEngine.ActiveState ? DiscountEngine.ActiveState : x.discount.State,
                x.discount.Revision, x.discount.State == DiscountEngine.ConfiguredState && x.assignment.State == DiscountEngine.ActiveState, x.discount.State, x.assignment.State,
                x.discount.OrganizationId == organizationId)).ToListAsync(ct);
        return new(items, count, page.CurrentPage, page.PageSize);
    }
    public async Task<DataListResponse<PlatformDiscountSummary>> PlatformDiscountDirectoryAsync(Pagination page, CancellationToken ct)
    {
        var search = page.SearchString?.ToUpperInvariant();
        var query = context.Set<DiscountConfiguration>().AsNoTracking().Where(x => search == null || x.Name.ToUpper().Contains(search));
        var count = await query.CountAsync(ct);
        var assignments = context.Set<DiscountOrganizationAssignment>().AsNoTracking();
        var all = page is DiscountTemplatePagination { IsAllRecord: true };
        var ordered = query.OrderBy(x => x.Name.ToUpper()).ThenBy(x => x.Name).ThenBy(x => x.Id).AsQueryable();
        if (!all) ordered = ordered.Skip((page.CurrentPage - 1) * page.PageSize).Take(page.PageSize);
        var items = await ordered.Select(x => new PlatformDiscountSummary(x.Id, x.Name, x.Type, x.Currency, x.State, x.Revision, x.OrganizationId,
                assignments.Count(a => a.DiscountId == x.Id), assignments.Count(a => a.DiscountId == x.Id && a.State == DiscountEngine.ActiveState), x.CreatedOn, x.ModifiedOn)).ToListAsync(ct);
        return all ? new(items, items.Count, 1, items.Count) : new(items, count, page.CurrentPage, page.PageSize);
    }
    public async Task<DataListResponse<AssignmentView>> DiscountAssignmentsAsync(Guid discountId, Pagination page, CancellationToken ct)
    {
        var search = page.SearchString?.ToUpperInvariant();
        var query = from assignment in context.Set<DiscountOrganizationAssignment>().AsNoTracking()
                    join discount in context.Set<DiscountConfiguration>().AsNoTracking() on assignment.DiscountId equals discount.Id
                    join organization in context.Set<Organization>().AsNoTracking() on assignment.OrganizationId equals organization.Id
                    where assignment.DiscountId == discountId && (search == null || organization.Name.ToUpper().Contains(search))
                    select new { assignment, discount, organization };
        var count = await query.CountAsync(ct);
        var items = await query.OrderBy(x => x.organization.Name.ToUpper()).ThenBy(x => x.organization.Name).ThenBy(x => x.organization.Id)
            .Skip((page.CurrentPage - 1) * page.PageSize).Take(page.PageSize)
            .Select(x => new AssignmentView(x.discount.Id, x.organization.Id, x.organization.Name, x.assignment.State, x.discount.State, x.discount.Currency, x.assignment.CreatedOn, x.assignment.ModifiedOn)).ToListAsync(ct);
        return new(items, count, page.CurrentPage, page.PageSize);
    }
    // The single definition of "may execute at checkout": assigned, assignment active, template configured (not draft/archived) and currency matching the organization.
    public Task<List<DiscountConfiguration>> ExecutableDiscountsAsync(Guid organizationId, string? currency, int take, CancellationToken ct) =>
        (from assignment in context.Set<DiscountOrganizationAssignment>().AsNoTracking()
         join discount in context.Set<DiscountConfiguration>().AsNoTracking() on assignment.DiscountId equals discount.Id
         join organization in context.Set<Organization>().AsNoTracking() on assignment.OrganizationId equals organization.Id
         where assignment.OrganizationId == organizationId && assignment.State == DiscountEngine.ActiveState && discount.State == DiscountEngine.ConfiguredState
            && discount.Currency == organization.Currency && (currency == null || discount.Currency == currency)
         orderby discount.Id
         select discount).Take(take).ToListAsync(ct);
    public Task<bool> IsDiscountExecutableAsync(Guid organizationId, Guid discountId, long revision, CancellationToken ct) =>
        (from assignment in context.Set<DiscountOrganizationAssignment>().AsNoTracking()
         join discount in context.Set<DiscountConfiguration>().AsNoTracking() on assignment.DiscountId equals discount.Id
         join organization in context.Set<Organization>().AsNoTracking() on assignment.OrganizationId equals organization.Id
         where assignment.OrganizationId == organizationId && assignment.DiscountId == discountId && assignment.State == DiscountEngine.ActiveState
            && discount.State == DiscountEngine.ConfiguredState && discount.Revision == revision && discount.Currency == organization.Currency
         select discount.Id).AnyAsync(ct);
    public Task<bool> CouponInUseAsync(Guid organizationId, string coupon, Guid exceptDiscountId, CancellationToken ct) =>
        (from assignment in context.Set<DiscountOrganizationAssignment>().AsNoTracking()
         join discount in context.Set<DiscountConfiguration>().AsNoTracking() on assignment.DiscountId equals discount.Id
         where assignment.OrganizationId == organizationId && assignment.State == DiscountEngine.ActiveState && discount.State == DiscountEngine.ConfiguredState
            && discount.Coupon == coupon && discount.Id != exceptDiscountId
         select discount.Id).AnyAsync(ct);
    public async Task<DataListResponse<DiscountConfigurationVersion>> DiscountVersionsAsync(Guid discountId, Pagination page, CancellationToken ct)
    {
        var query = context.Set<DiscountConfigurationVersion>().AsNoTracking().Where(x => x.DiscountId == discountId);
        var count = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.Revision).Skip((page.CurrentPage - 1) * page.PageSize).Take(page.PageSize).ToListAsync(ct);
        return new(items, count, page.CurrentPage, page.PageSize);
    }
    public async Task<DataListResponse<DiscountExclusionPolicyVersion>> DiscountPolicyVersionsAsync(Guid organizationId, Guid policyId, Pagination page, CancellationToken ct)
    {
        var query = context.Set<DiscountExclusionPolicyVersion>().AsNoTracking().Where(x => x.OrganizationId == organizationId && x.PolicyId == policyId);
        var count = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.Revision).Skip((page.CurrentPage - 1) * page.PageSize).Take(page.PageSize).ToListAsync(ct);
        return new(items, count, page.CurrentPage, page.PageSize);
    }
    public Task<List<DiscountReference>> DiscountReferencesAsync(Guid organizationId, Guid? discountId, Guid? policyId, CancellationToken ct)
    {
        if (discountId.HasValue == policyId.HasValue) throw new ArgumentException("Choose exactly one reference owner.");
        return context.Set<DiscountReference>().Where(x => x.OrganizationId == organizationId && x.DiscountId == discountId && x.PolicyId == policyId).ToListAsync(ct);
    }
    public async Task<ReferenceCatalog> DiscountReferenceCatalogAsync(Guid organizationId, Guid[] storeIds, Guid[] categoryIds, Guid[] productIds, CancellationToken ct)
    {
        var stores = await context.Set<Location>().AsNoTracking().Where(x => x.OrganizationId == organizationId && storeIds.Contains(x.Id) && x.IsActive).Select(x => x.Id).ToArrayAsync(ct);
        var categories = await context.Set<Category>().AsNoTracking().Where(x => x.OrganizationId == organizationId && categoryIds.Contains(x.Id)).Select(x => x.Id).ToArrayAsync(ct);
        var products = await context.Set<Product>().AsNoTracking().Where(x => x.OrganizationId == organizationId && productIds.Contains(x.Id))
            .Select(x => new ProductReference(x.Id, x.CategoryId, x.IsActive && x.MergedIntoId == null && x.MinimumAge == 0)).ToArrayAsync(ct);
        return new(stores, categories, products);
    }
}
