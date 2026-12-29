using System.Text.Json;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Validation;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.DiscountDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    private async Task PlatformDiscountAccessAsync(CancellationToken ct)
    {
        if (!Platform) throw PosException.Forbidden();
        await ActorAsync(ct);
        if (await uow.UserRepository.FindSessionAsync(x => x.Id == request.SessionId && x.UserId == ActorId && !x.Revoked && x.ExpiresOn > DateTime.UtcNow, ct, false) == null)
            throw new PosException(401, "Session expired or revoked.");
    }
    private async Task<Organization> DiscountOrganizationAsync(Guid organizationId, CancellationToken ct)
    {
        await PlatformDiscountAccessAsync(ct);
        await OrganizationScopeAsync(organizationId, ct);
        return await Repository.FindAsync<Organization>(x => x.Id == organizationId, ct) ?? throw PosException.Missing();
    }
    // Platform administrators target any organization; Owner/Admin only their own. Templates stay platform-only.
    private async Task<Organization> ManagedDiscountOrganizationAsync(Guid organizationId, CancellationToken ct)
    {
        if (!Platform && !OrganizationAdmin) throw PosException.Forbidden();
        await OrganizationScopeAsync(organizationId, ct);
        if (await uow.UserRepository.FindSessionAsync(x => x.Id == request.SessionId && x.UserId == ActorId && !x.Revoked && x.ExpiresOn > DateTime.UtcNow, ct, false) == null)
            throw new PosException(401, "Session expired or revoked.");
        return await Repository.FindAsync<Organization>(x => x.Id == organizationId, ct) ?? throw PosException.Missing();
    }
    private async Task<DiscountConfiguration> FindDiscountAsync(Guid id, CancellationToken ct) =>
        await Repository.FindAsync<DiscountConfiguration>(x => x.Id == id, ct) ?? throw PosException.Missing();
    private async Task<(DiscountConfiguration Discount, DiscountOrganizationAssignment Assignment)> FindAssignedDiscountAsync(Guid organizationId, Guid id, CancellationToken ct)
    {
        var assignment = await Repository.FindAsync<DiscountOrganizationAssignment>(x => x.DiscountId == id && x.OrganizationId == organizationId, ct) ?? throw PosException.Missing();
        return (await FindDiscountAsync(id, ct), assignment);
    }
    // Legacy clients see one lifecycle per organization: a configured template that is active for the organization reads as "active".
    private static string EffectiveDiscountState(string discountState, string assignmentState) =>
        discountState == DiscountEngine.ConfiguredState && assignmentState == DiscountEngine.ActiveState ? DiscountEngine.ActiveState : discountState;
    private Task<DiscountExclusionPolicy?> FindDiscountPolicyAsync(Guid organizationId, CancellationToken ct) =>
        Repository.FindAsync<DiscountExclusionPolicy>(x => x.OrganizationId == organizationId, ct);
    private static ConfigurationInput ReadDiscountConfiguration(string json) => JsonSerializer.Deserialize<ConfigurationInput>(json, JsonOptions)
        ?? throw new InvalidOperationException("Stored discount configuration is invalid.");
    private static Guid[] ReadPolicyProducts(DiscountExclusionPolicy? policy) => policy == null ? [] : JsonSerializer.Deserialize<Guid[]>(policy.ProductIdsJson, JsonOptions)
        ?? throw new InvalidOperationException("Stored discount policy is invalid.");
    private static long NextDiscountRevision(long revision) => revision == long.MaxValue ? throw PosException.Conflict("Revision limit reached.") : revision + 1;

    // PlatformAdmin manages; Owner/Admin and the selected-store Manager read the summary directory only (no configuration bodies).
    public async Task<ResponseMessage> DiscountsAsync(Guid organizationId, Pagination page, CancellationToken ct)
    {
        if (Platform) await DiscountOrganizationAsync(organizationId, ct);
        else
        {
            if (request.Role is not (UserRole.Owner or UserRole.Admin or UserRole.Manager)) throw PosException.Forbidden();
            await OrganizationScopeAsync(organizationId, ct);
            if (request.Role == UserRole.Manager) await StoreScopeAsync(organizationId, await SelectedStoreAsync(ct), false, ct);
        }
        return ResponseMessage.Ok(await Repository.DiscountDirectoryAsync(organizationId, page, ct));
    }
    public async Task<ResponseMessage> DiscountAsync(Guid organizationId, Guid id, CancellationToken ct)
    {
        await ManagedDiscountOrganizationAsync(organizationId, ct);
        var (row, assignment) = await FindAssignedDiscountAsync(organizationId, id, ct);
        return ResponseMessage.Ok(await DiscountViewAsync(row, assignment.State, organizationId, ct));
    }

    // Organization-owned discount (created before templates): references are enforced against the owning organization and it is assigned to it, inactive.
    public async Task<ResponseMessage> SaveDiscountAsync(Guid organizationId, Guid? id, ConfigurationInput model, long expectedRevision, string key, CancellationToken ct)
    {
        await ManagedDiscountOrganizationAsync(organizationId, ct);
        return await MutateAsync("Alpha.Discount.Save", key, new { organizationId, id, model, expectedRevision }, async () =>
        {
            var organization = await ManagedDiscountOrganizationAsync(organizationId, ct);
            DiscountConfiguration? existing = null;
            if (id.HasValue)
            {
                existing = await FindDiscountAsync(id.Value, ct);
                if (existing.OrganizationId != organizationId) throw PosException.Conflict("Platform discounts are edited through the platform discount endpoints.");
            }
            var (row, _, policy, errors) = await ApplyDiscountConfigurationAsync(existing, organizationId, model, expectedRevision, organization.Currency, ct);
            var assignment = await Repository.FindAsync<DiscountOrganizationAssignment>(x => x.DiscountId == row.Id && x.OrganizationId == organizationId, ct);
            if (assignment == null)
            {
                assignment = new DiscountOrganizationAssignment { DiscountId = row.Id, OrganizationId = organizationId };
                Repository.Add(assignment);
            }
            return await DiscountViewAsync(row, assignment.State, organizationId, ct, policy, errors);
        }, ct);
    }
    public async Task<ResponseMessage> DiscountLifecycleAsync(Guid organizationId, Guid id, LifecycleInput model, string key, CancellationToken ct)
    {
        await ManagedDiscountOrganizationAsync(organizationId, ct);
        return await MutateAsync("Alpha.Discount.Lifecycle", key, new { organizationId, id, model }, async () =>
        {
            var organization = await ManagedDiscountOrganizationAsync(organizationId, ct);
            var (row, assignment) = await FindAssignedDiscountAsync(organizationId, id, ct);
            if (model.ExpectedRevision != row.Revision) throw PosException.Conflict("Discount revision changed. Reload before changing lifecycle.");
            var current = EffectiveDiscountState(row.State, assignment.State);
            if (current == DiscountEngine.ArchivedState || current == model.State) throw PosException.Conflict("Lifecycle transition is not permitted.");
            switch (model.State)
            {
                case DiscountEngine.ActiveState:
                    if (current != DiscountEngine.ConfiguredState) throw PosException.Conflict("Lifecycle transition is not permitted.");
                    await ActivateAssignmentAsync(row, assignment, organization, ct);
                    break;
                case "paused":
                    // A pause is the organization's own deactivation; the template stays configured.
                    if (current != DiscountEngine.ActiveState) throw PosException.Conflict("Lifecycle transition is not permitted.");
                    SetAssignmentState(assignment, DiscountEngine.InactiveState, "Alpha.Discount.Deactivated");
                    break;
                default:
                    // Template lifecycle is shared by every assigned organization, so only the owning organization's own discounts may change it here.
                    if (row.OrganizationId != organizationId) throw PosException.Conflict("Platform discounts change lifecycle through the platform discount endpoints.");
                    await ChangeTemplateStateAsync(row, model.State, ct);
                    break;
            }
            return await DiscountViewAsync(row, assignment.State, organizationId, ct);
        }, ct);
    }
    public async Task<ResponseMessage> DiscountHistoryAsync(Guid organizationId, Guid id, Pagination page, CancellationToken ct)
    {
        await ManagedDiscountOrganizationAsync(organizationId, ct);
        await FindAssignedDiscountAsync(organizationId, id, ct);
        return await DiscountVersionPageAsync(id, page, ct);
    }
    private async Task<ResponseMessage> DiscountVersionPageAsync(Guid id, Pagination page, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(page.SearchString)) throw DiscountValidation.Error("searchString", "Version history does not support search.");
        var versions = await Repository.DiscountVersionsAsync(id, page, ct);
        return ResponseMessage.Ok(new DataListResponse<VersionView>(versions.Items.Select(x => new VersionView(x.Revision, x.State, ReadDiscountConfiguration(x.ConfigurationJson), x.ActorId, x.CreatedOn)).ToArray(), versions.TotalCount, versions.CurrentPage, versions.PageSize));
    }

    // Shared by organization-owned and platform saves. ownerOrganizationId null means a template, whose organization-specific
    // references cannot be verified here and are validated against each organization when it is assigned or activated.
    private async Task<(DiscountConfiguration Row, ConfigurationInput Value, DiscountExclusionPolicy? Policy, Dictionary<string, string[]> Errors)> ApplyDiscountConfigurationAsync(
        DiscountConfiguration? existing, Guid? ownerOrganizationId, ConfigurationInput model, long expectedRevision, string currency, CancellationToken ct)
    {
        var value = DiscountValidation.Normalize(model, currency);
        var row = existing ?? new DiscountConfiguration { OrganizationId = ownerOrganizationId, CreatedBy = ActorId };
        if (expectedRevision != (existing != null ? row.Revision : 0)) throw PosException.Conflict("Discount revision changed. Reload before saving.");
        if (row.State == DiscountEngine.ArchivedState) throw PosException.Conflict("Archived discounts are immutable.");
        if (existing != null && row.Currency != currency && await Repository.AnyAsync<DiscountOrganizationAssignment>(x => x.DiscountId == row.Id, ct))
            throw PosException.Conflict("Currency cannot change while the discount is assigned to organizations.");
        DiscountExclusionPolicy? policy = null;
        var errors = new Dictionary<string, string[]>();
        var references = new List<DiscountReference>();
        if (ownerOrganizationId is Guid owner)
        {
            policy = await FindDiscountPolicyAsync(owner, ct);
            references = DiscountTargeting.References(owner, value);
            errors = DiscountTargeting.ReferenceErrors(value, await DiscountCatalogAsync(owner, references, ct), ReadPolicyProducts(policy).ToHashSet());
            if (errors.Count > 0) throw new FieldValidationException(errors);
        }
        var coupon = value.Application.Coupon;
        if (coupon != null && await Repository.AnyAsync<DiscountConfiguration>(x => x.OrganizationId == ownerOrganizationId && x.Coupon == coupon && x.Id != row.Id, ct))
            throw DiscountValidation.Error("application.coupon", "Coupon is already reserved by another discount in this scope.");
        row.Name = value.Name; row.Currency = currency; row.Type = DiscountValidation.TypeOf(value.Benefit);
        // Editing returns the template to draft, which takes it out of execution for every organization until it is configured again.
        row.State = DiscountEngine.DraftState; row.Coupon = coupon;
        row.ConfigurationJson = JsonSerializer.Serialize(value, JsonOptions);
        if (row.ConfigurationJson.Length > 65536) throw DiscountValidation.Error("configuration", "Configuration exceeds 65536 characters.");
        if (existing != null) row.Revision = NextDiscountRevision(row.Revision); else Repository.Add(row);
        row.ModifiedOn = DateTime.UtcNow;
        if (ownerOrganizationId is Guid organizationId) await ReplaceDiscountReferencesAsync(organizationId, row.Id, null, references, ct);
        AddDiscountVersion(row);
        AuditOrganization(ownerOrganizationId ?? OrgId, existing != null ? "Alpha.Discount.Updated" : "Alpha.Discount.Created", row.Id);
        return (row, value, policy, errors);
    }
    private async Task ChangeTemplateStateAsync(DiscountConfiguration row, string state, CancellationToken ct)
    {
        if (row.State == DiscountEngine.ArchivedState || row.State == state) throw PosException.Conflict("Lifecycle transition is not permitted.");
        if (state == DiscountEngine.ConfiguredState && row.OrganizationId is Guid owner)
        {
            var value = ReadDiscountConfiguration(row.ConfigurationJson);
            var catalog = await DiscountCatalogAsync(owner, DiscountTargeting.References(owner, value), ct);
            if (DiscountTargeting.ReferenceErrors(value, catalog, ReadPolicyProducts(await FindDiscountPolicyAsync(owner, ct)).ToHashSet()).Count > 0)
                throw PosException.Conflict("Configuration has unavailable or excluded references; correct it before marking configured.");
        }
        row.State = state; row.Revision = NextDiscountRevision(row.Revision); row.ModifiedOn = DateTime.UtcNow;
        AddDiscountVersion(row);
        AuditOrganization(row.OrganizationId ?? OrgId, "Alpha.Discount.LifecycleChanged", row.Id, reason: state);
    }

    // Everything that must hold for a template to run in one organization. Re-evaluated on activation because the organization's catalog changes.
    private async Task ValidateAssignmentTargetAsync(DiscountConfiguration row, Organization organization, CancellationToken ct)
    {
        if (row.State == DiscountEngine.ArchivedState) throw PosException.Conflict("Archived discounts cannot be assigned or activated.");
        if (row.OrganizationId.HasValue && row.OrganizationId != organization.Id)
            throw DiscountValidation.Error("organizationId", "This discount belongs to another organization and cannot be assigned to this one.");
        if (row.Currency != organization.Currency)
            throw DiscountValidation.Error("organizationId", $"Discount currency {row.Currency} does not match organization currency {organization.Currency}.");
        var value = ReadDiscountConfiguration(row.ConfigurationJson);
        var catalog = await DiscountCatalogAsync(organization.Id, DiscountTargeting.References(organization.Id, value), ct);
        var errors = DiscountTargeting.ReferenceErrors(value, catalog, ReadPolicyProducts(await FindDiscountPolicyAsync(organization.Id, ct)).ToHashSet());
        if (errors.Count > 0) throw new FieldValidationException(errors);
    }
    private async Task ActivateAssignmentAsync(DiscountConfiguration row, DiscountOrganizationAssignment assignment, Organization organization, CancellationToken ct)
    {
        if (assignment.State == DiscountEngine.ActiveState) throw PosException.Conflict("Discount is already active for this organization.");
        await ValidateAssignmentTargetAsync(row, organization, ct);
        if (row.State != DiscountEngine.ConfiguredState) throw PosException.Conflict("Only configured discounts can be activated.");
        var unsupported = DiscountEngine.UnsupportedFeatures(ReadDiscountConfiguration(row.ConfigurationJson));
        if (unsupported.Count > 0) throw PosException.Conflict("Only ready configurations using executable features can be activated: " + string.Join(", ", unsupported) + ".");
        if (row.Coupon != null && await Repository.CouponInUseAsync(organization.Id, row.Coupon, row.Id, ct))
            throw PosException.Conflict("Another active discount in this organization already uses this coupon.");
        SetAssignmentState(assignment, DiscountEngine.ActiveState, "Alpha.Discount.Activated");
    }
    private void SetAssignmentState(DiscountOrganizationAssignment assignment, string state, string action)
    {
        assignment.State = state;
        assignment.Revision = NextDiscountRevision(assignment.Revision);
        assignment.ModifiedOn = DateTime.UtcNow;
        AuditOrganization(assignment.OrganizationId, action, assignment.DiscountId);
    }

    public async Task<ResponseMessage> DiscountPolicyAsync(Guid organizationId, CancellationToken ct)
    {
        await DiscountOrganizationAsync(organizationId, ct);
        var policy = await FindDiscountPolicyAsync(organizationId, ct);
        return ResponseMessage.Ok(new PolicyView(organizationId, policy?.Revision ?? 0, ReadPolicyProducts(policy)));
    }
    public async Task<ResponseMessage> SaveDiscountPolicyAsync(Guid organizationId, PolicyInput model, string key, CancellationToken ct)
    {
        await DiscountOrganizationAsync(organizationId, ct);
        return await MutateAsync("Alpha.Discount.Policy", key, new { organizationId, model }, async () =>
        {
            await DiscountOrganizationAsync(organizationId, ct);
            var ids = DiscountValidation.PolicyIds(model.ProductIds);
            var policy = await FindDiscountPolicyAsync(organizationId, ct);
            if (model.ExpectedRevision < 0 || model.ExpectedRevision != (policy?.Revision ?? 0)) throw PosException.Conflict("Exclusion policy revision changed. Reload before saving.");
            var catalog = await Repository.DiscountReferenceCatalogAsync(organizationId, [], [], ids, ct);
            if (ids.Except(catalog.Products.Select(x => x.Id)).Any()) throw DiscountValidation.Error("productIds", "Every excluded product must exist in the target organization.");
            if (policy == null) { policy = new DiscountExclusionPolicy { OrganizationId = organizationId }; Repository.Add(policy); }
            else policy.Revision = NextDiscountRevision(policy.Revision);
            policy.ProductIdsJson = JsonSerializer.Serialize(ids, JsonOptions);
            await ReplaceDiscountReferencesAsync(organizationId, null, policy.Id, ids.Select(id => new DiscountReference { OrganizationId = organizationId, ProductId = id, Kind = "global-product" }).ToList(), ct);
            Repository.Add(new DiscountExclusionPolicyVersion { OrganizationId = organizationId, PolicyId = policy.Id, Revision = policy.Revision, ProductIdsJson = policy.ProductIdsJson, ActorId = ActorId });
            AuditOrganization(organizationId, "Alpha.Discount.GlobalExclusionsChanged", policy.Id);
            return new PolicyView(organizationId, policy.Revision, ids);
        }, ct);
    }
    public async Task<ResponseMessage> DiscountPolicyHistoryAsync(Guid organizationId, Pagination page, CancellationToken ct)
    {
        await DiscountOrganizationAsync(organizationId, ct);
        if (!string.IsNullOrEmpty(page.SearchString)) throw DiscountValidation.Error("searchString", "Version history does not support search.");
        var policy = await FindDiscountPolicyAsync(organizationId, ct);
        if (policy == null) return ResponseMessage.Ok(new DataListResponse<PolicyVersionView>([], 0, page.CurrentPage, page.PageSize));
        var history = await Repository.DiscountPolicyVersionsAsync(organizationId, policy.Id, page, ct);
        return ResponseMessage.Ok(new DataListResponse<PolicyVersionView>(history.Items.Select(x => new PolicyVersionView(x.Revision, JsonSerializer.Deserialize<Guid[]>(x.ProductIdsJson, JsonOptions)!, x.ActorId, x.CreatedOn)).ToArray(), history.TotalCount, history.CurrentPage, history.PageSize));
    }
    private void AddDiscountVersion(DiscountConfiguration row) => Repository.Add(new DiscountConfigurationVersion { OrganizationId = row.OrganizationId, DiscountId = row.Id, Revision = row.Revision, State = row.State, ConfigurationJson = row.ConfigurationJson, ActorId = ActorId });
    private Task<ReferenceCatalog> DiscountCatalogAsync(Guid organizationId, List<DiscountReference> references, CancellationToken ct) => Repository.DiscountReferenceCatalogAsync(organizationId,
        references.Where(x => x.StoreId.HasValue).Select(x => x.StoreId!.Value).Distinct().ToArray(),
        references.Where(x => x.CategoryId.HasValue).Select(x => x.CategoryId!.Value).Distinct().ToArray(),
        references.Where(x => x.ProductId.HasValue).Select(x => x.ProductId!.Value).Distinct().ToArray(), ct);
    private async Task ReplaceDiscountReferencesAsync(Guid organizationId, Guid? discountId, Guid? policyId, List<DiscountReference> desired, CancellationToken ct)
    {
        var current = await Repository.DiscountReferencesAsync(organizationId, discountId, policyId, ct);
        static (string, Guid?, Guid?, Guid?) Identity(DiscountReference value) => (value.Kind, value.ProductId, value.CategoryId, value.StoreId);
        var desiredIds = desired.Select(Identity).ToHashSet();
        var currentIds = current.Select(Identity).ToHashSet();
        foreach (var reference in current.Where(x => !desiredIds.Contains(Identity(x)))) Repository.Remove(reference);
        foreach (var reference in desired.Where(x => !currentIds.Contains(Identity(x))))
        { reference.DiscountId = discountId; reference.PolicyId = policyId; Repository.Add(reference); }
    }
    private async Task<DiscountView> DiscountViewAsync(DiscountConfiguration row, string assignmentState, Guid organizationId, CancellationToken ct, DiscountExclusionPolicy? policy = null, Dictionary<string, string[]>? errors = null)
    {
        var value = ReadDiscountConfiguration(row.ConfigurationJson);
        policy ??= await FindDiscountPolicyAsync(organizationId, ct);
        errors ??= DiscountTargeting.ReferenceErrors(value, await DiscountCatalogAsync(organizationId, DiscountTargeting.References(organizationId, value), ct), ReadPolicyProducts(policy).ToHashSet());
        var blockers = DiscountEngine.UnsupportedFeatures(value);
        if (errors.Count != 0) blockers.Add("unavailable-or-excluded-references");
        var state = EffectiveDiscountState(row.State, assignmentState);
        if (state != DiscountEngine.ActiveState) blockers.Add("not-active");
        return new(row.Id, organizationId, state, row.Revision, value, new(errors.Count == 0, blockers.Count == 0, blockers.ToArray()), policy?.Revision ?? 0, row.CreatedOn, row.ModifiedOn, row.State, assignmentState);
    }
}
