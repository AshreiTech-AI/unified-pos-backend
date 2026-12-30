using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Validation;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.DiscountDTO;

namespace UnifiedPOS.Application.Services;

// Platform-level discount templates and their explicit per-organization assignments.
public sealed partial class AlphaService
{
    public async Task<ResponseMessage> PlatformDiscountsAsync(Pagination page, CancellationToken ct)
    {
        await AuthorizeDiscountAssignmentAsync(OrgId, ct);
        return ResponseMessage.Ok(await Repository.PlatformDiscountDirectoryAsync(Platform ? null : OrgId, page, ct));
    }

    public async Task<ResponseMessage> PlatformDiscountAsync(Guid id, CancellationToken ct)
    {
        await PlatformDiscountAccessAsync(ct);
        return ResponseMessage.Ok(await PlatformDiscountViewAsync(await FindDiscountAsync(id, ct), ct));
    }

    public async Task<ResponseMessage> SavePlatformDiscountAsync(Guid? id, ConfigurationInput model, long expectedRevision, string key, CancellationToken ct)
    {
        await PlatformDiscountAccessAsync(ct);
        return await MutateAsync("Alpha.PlatformDiscount.Save", key, new { id, model, expectedRevision }, async () =>
        {
            await PlatformDiscountAccessAsync(ct);
            if (model == null) throw DiscountValidation.Error("configuration", "Configuration is required.");
            if (model.Currency is not string currency || !DiscountValidation.SupportedCurrencies.Contains(currency))
                throw DiscountValidation.Error("currency", $"Choose one of: {string.Join(", ", DiscountValidation.SupportedCurrencies)}.");
            DiscountConfiguration? existing = null;
            if (id.HasValue)
            {
                existing = await FindDiscountAsync(id.Value, ct);
                if (existing.TemplateDeletedOn.HasValue) throw PosException.Conflict("This template was deleted and can no longer be changed.");
                if (existing.OrganizationId.HasValue) throw PosException.Conflict("This discount belongs to one organization; edit it through the organization discount endpoints.");
            }
            var (row, _, _, _) = await ApplyDiscountConfigurationAsync(existing, null, model, expectedRevision, currency, ct);
            return await PlatformDiscountViewAsync(row, ct);
        }, ct);
    }

    public async Task<ResponseMessage> PlatformDiscountLifecycleAsync(Guid id, TemplateLifecycleInput model, string key, CancellationToken ct)
    {
        await PlatformDiscountAccessAsync(ct);
        return await MutateAsync("Alpha.PlatformDiscount.Lifecycle", key, new { id, model }, async () =>
        {
            await PlatformDiscountAccessAsync(ct);
            var row = await FindDiscountAsync(id, ct);
            if (row.TemplateDeletedOn.HasValue) throw PosException.Conflict("This template was deleted and can no longer be changed.");
            if (model.ExpectedRevision != row.Revision) throw PosException.Conflict("Discount revision changed. Reload before changing lifecycle.");
            await ChangeTemplateStateAsync(row, model.State, ct);
            return await PlatformDiscountViewAsync(row, ct);
        }, ct);
    }

    // Only the template list loses it: assignments, their state and checkout behaviour are untouched.
    public async Task<ResponseMessage> DeletePlatformDiscountAsync(Guid id, string key, CancellationToken ct)
    {
        await PlatformDiscountAccessAsync(ct);
        return await MutateAsync("Alpha.PlatformDiscount.Delete", key, new { id }, async () =>
        {
            await PlatformDiscountAccessAsync(ct);
            var row = await FindDiscountAsync(id, ct);
            if (row.TemplateDeletedOn.HasValue) throw PosException.Conflict("This template is already deleted.");
            row.TemplateDeletedOn = row.ModifiedOn = DateTime.UtcNow;
            AuditOrganization(row.OrganizationId ?? OrgId, "Alpha.Discount.TemplateDeleted", row.Id);
            return await PlatformDiscountViewAsync(row, ct);
        }, ct);
    }

    public async Task<ResponseMessage> PlatformDiscountHistoryAsync(Guid id, Pagination page, CancellationToken ct)
    {
        await PlatformDiscountAccessAsync(ct);
        await FindDiscountAsync(id, ct);
        return await DiscountVersionPageAsync(id, page, ct);
    }

    public async Task<ResponseMessage> DiscountAssignmentsAsync(Guid id, Pagination page, CancellationToken ct)
    {
        await PlatformDiscountAccessAsync(ct);
        await FindDiscountAsync(id, ct);
        return ResponseMessage.Ok(await Repository.DiscountAssignmentsAsync(id, page, ct));
    }

    // New assignments start inactive: the organization (or PlatformAdmin on its behalf) opts in through activate.
    public async Task<ResponseMessage> AssignDiscountAsync(Guid id, DiscountAssignmentInput model, string key, CancellationToken ct)
    {
        var organizationId = model?.OrganizationId is { } given && given != Guid.Empty ? given : throw DiscountValidation.Error("organizationId", "Organization id is required.");
        await AuthorizeDiscountAssignmentAsync(organizationId, ct);
        return await MutateAsync("Alpha.PlatformDiscount.Assign", key, new { id, model }, async () =>
        {
            await AuthorizeDiscountAssignmentAsync(organizationId, ct);
            var row = await FindDiscountAsync(id, ct);
            if (row.TemplateDeletedOn.HasValue) throw PosException.Conflict("This template was deleted and can no longer be assigned.");
            var organization = await Repository.FindAsync<Organization>(x => x.Id == organizationId, ct) ?? throw PosException.Missing();
            await ValidateAssignmentTargetAsync(row, organization, ct);
            if (await Repository.AnyAsync<DiscountOrganizationAssignment>(x => x.DiscountId == id && x.OrganizationId == organizationId, ct))
                throw PosException.Conflict("Discount is already assigned to this organization.");
            var assignment = new DiscountOrganizationAssignment { DiscountId = id, OrganizationId = organizationId };
            Repository.Add(assignment);
            AuditOrganization(organizationId, "Alpha.Discount.Assigned", id);
            return AssignmentFor(row, assignment, organization.Name);
        }, ct);
    }

    public async Task<ResponseMessage> UnassignDiscountAsync(Guid id, Guid organizationId, string key, CancellationToken ct)
    {
        await PlatformDiscountAccessAsync(ct);
        return await MutateAsync("Alpha.PlatformDiscount.Unassign", key, new { id, organizationId }, async () =>
        {
            await PlatformDiscountAccessAsync(ct);
            var (row, assignment) = await FindAssignedDiscountAsync(organizationId, id, ct);
            var organization = await Repository.FindAsync<Organization>(x => x.Id == organizationId, ct) ?? throw PosException.Missing();
            var removed = AssignmentFor(row, assignment, organization.Name);
            Repository.Remove(assignment);
            AuditOrganization(organizationId, "Alpha.Discount.Unassigned", id);
            return removed;
        }, ct);
    }

    public Task<ResponseMessage> ActivateDiscountAsync(Guid organizationId, Guid id, string key, CancellationToken ct) =>
        SetOrganizationDiscountStateAsync(organizationId, id, true, key, ct);

    public Task<ResponseMessage> DeactivateDiscountAsync(Guid organizationId, Guid id, string key, CancellationToken ct) =>
        SetOrganizationDiscountStateAsync(organizationId, id, false, key, ct);

    // Each organization toggles only its own assignment row, so one organization's choice can never change another's.
    private async Task<ResponseMessage> SetOrganizationDiscountStateAsync(Guid organizationId, Guid id, bool activate, string key, CancellationToken ct)
    {
        await AuthorizeOrganizationDiscountToggleAsync(organizationId, ct);
        return await MutateAsync(activate ? "Alpha.Discount.Activate" : "Alpha.Discount.Deactivate", key, new { organizationId, id }, async () =>
        {
            await AuthorizeOrganizationDiscountToggleAsync(organizationId, ct);
            var organization = await Repository.FindAsync<Organization>(x => x.Id == organizationId, ct) ?? throw PosException.Missing();
            var (row, assignment) = await FindAssignedDiscountAsync(organizationId, id, ct);
            if (activate) await ActivateAssignmentAsync(row, assignment, organization, ct);
            else
            {
                if (assignment.State == DiscountEngine.InactiveState) throw PosException.Conflict("Discount is already inactive for this organization.");
                SetAssignmentState(assignment, DiscountEngine.InactiveState, "Alpha.Discount.Deactivated");
            }
            return AssignmentFor(row, assignment, organization.Name);
        }, ct);
    }

    private Task AuthorizeDiscountAssignmentAsync(Guid organizationId, CancellationToken ct) =>
        Platform ? PlatformDiscountAccessAsync(ct) : AuthorizeOrganizationDiscountToggleAsync(organizationId, ct);

    private async Task AuthorizeOrganizationDiscountToggleAsync(Guid organizationId, CancellationToken ct)
    {
        if (request.Role is not (UserRole.PlatformAdmin or UserRole.Owner or UserRole.Admin)) throw PosException.Forbidden();
        await OrganizationScopeAsync(organizationId, ct);
        if (await uow.UserRepository.FindSessionAsync(x => x.Id == request.SessionId && x.UserId == ActorId && !x.Revoked && x.ExpiresOn > DateTime.UtcNow, ct, false) == null)
            throw new PosException(401, "Session expired or revoked.");
    }

    private static AssignmentView AssignmentFor(DiscountConfiguration row, DiscountOrganizationAssignment assignment, string organizationName) =>
        new(row.Id, assignment.OrganizationId, organizationName, assignment.State, row.State, row.Currency, assignment.CreatedOn, assignment.ModifiedOn);

    private async Task<PlatformDiscountView> PlatformDiscountViewAsync(DiscountConfiguration row, CancellationToken ct)
    {
        var value = ReadDiscountConfiguration(row.ConfigurationJson);
        var blockers = DiscountEngine.UnsupportedFeatures(value);
        var referencesReady = true;
        if (row.OrganizationId is Guid owner)
        {
            var catalog = await DiscountCatalogAsync(owner, DiscountTargeting.References(owner, value), ct);
            referencesReady = DiscountTargeting.ReferenceErrors(value, catalog, ReadPolicyProducts(await FindDiscountPolicyAsync(owner, ct)).ToHashSet()).Count == 0;
            if (!referencesReady) blockers.Add("unavailable-or-excluded-references");
        }
        if (row.State != DiscountEngine.ConfiguredState) blockers.Add("not-configured");
        return new(row.Id, row.Name, value.Description, row.Type, row.Currency, row.State, row.Revision, row.OrganizationId, value,
            new(referencesReady, blockers.Count == 0, blockers.ToArray()), row.CreatedBy, row.CreatedOn, row.ModifiedOn, row.TemplateDeletedOn.HasValue);
    }
}
