using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Services;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using Xunit;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.DiscountDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    private static ConfigurationInput Template(string name = "Generic", string currency = "PKR", string method = "automatic") =>
        new() { Name = name, Currency = currency, Benefit = new Percentage { BasisPoints = 1000 }, Application = new() { Method = method } };

    private static async Task<PlatformDiscountView> CreateTemplateAsync(AlphaService platform, ConfigurationInput? input = null, bool configured = true)
    {
        var draft = DiscountData<PlatformDiscountView>(await platform.SavePlatformDiscountAsync(null, input ?? Template(), 0, Key(), default));
        return configured ? DiscountData<PlatformDiscountView>(await platform.PlatformDiscountLifecycleAsync(draft.Id, new() { ExpectedRevision = draft.Revision, State = "configured" }, Key(), default)) : draft;
    }

    private static async Task<AssignmentView> AssignAsync(AlphaService platform, Guid discountId, Guid organizationId) =>
        DiscountData<AssignmentView>(await platform.AssignDiscountAsync(discountId, new() { OrganizationId = organizationId }, Key(), default));

    private static async Task<(Organization Organization, User Owner, Session Session)> AddOrganizationAsync(Fixture f, string name, string currency = "PKR")
    {
        f.Context.ChangeTracker.Clear();
        var organization = new Organization { Name = name, Currency = currency };
        var owner = new User { Role = UserRole.Owner, OrganizationId = organization.Id, NormalizedUserName = Guid.NewGuid().ToString(), UserName = name };
        var session = new Session { UserId = owner.Id, RefreshTokenHash = Guid.NewGuid().ToString(), ExpiresOn = DateTime.UtcNow.AddHours(1) };
        f.Context.AddRange(organization, owner, session);
        await f.Context.SaveChangesAsync(); f.Context.ChangeTracker.Clear();
        return (organization, owner, session);
    }

    private static async Task<string> AssignmentStateAsync(Fixture f, Guid discountId, Guid organizationId) =>
        (await f.Context.Set<DiscountOrganizationAssignment>().AsNoTracking().SingleAsync(x => x.DiscountId == discountId && x.OrganizationId == organizationId)).State;

    [Fact]
    public async Task PlatformAdminCreatesTemplateWithoutOrganizationAndOnlyPlatformAdminManagesIt()
    {
        using var f = await Fixture.Create(); var actor = await f.AddActor(UserRole.PlatformAdmin, true); var platform = f.For(actor.User, actor.Session);
        var created = DiscountData<PlatformDiscountView>(await platform.SavePlatformDiscountAsync(null, Template(), 0, Key(), default));
        Assert.Equal(("draft", "PKR", 1L), (created.State, created.Currency, created.Revision)); Assert.Null(created.OwnerOrganizationId);
        var row = await f.Context.Set<DiscountConfiguration>().AsNoTracking().SingleAsync(x => x.Id == created.Id);
        Assert.Null(row.OrganizationId); Assert.NotNull(row.CreatedBy);
        Assert.Empty(await f.Context.Set<DiscountOrganizationAssignment>().ToListAsync());
        Assert.Contains("not-configured", created.Readiness.Blockers);

        var noCurrency = Template(); noCurrency.Currency = null;
        Assert.Contains("currency", (await Assert.ThrowsAsync<FieldValidationException>(() => platform.SavePlatformDiscountAsync(null, noCurrency, 0, Key(), default))).Errors.Keys);
        var unsupported = Template(currency: "XXX");
        Assert.Contains("currency", (await Assert.ThrowsAsync<FieldValidationException>(() => platform.SavePlatformDiscountAsync(null, unsupported, 0, Key(), default))).Errors.Keys);

        var renamed = Template("Renamed");
        var updated = DiscountData<PlatformDiscountView>(await platform.SavePlatformDiscountAsync(created.Id, renamed, 1, Key(), default));
        Assert.Equal((2L, "Renamed"), (updated.Revision, updated.Name));
        await AssertDiscountStatus(409, () => platform.SavePlatformDiscountAsync(created.Id, renamed, 1, Key(), default));

        foreach (var role in new[] { UserRole.Owner, UserRole.Admin, UserRole.Manager, UserRole.Cashier })
        {
            var persona = await f.AddActor(role); var tenant = f.For(persona.User, persona.Session);
            if (role is UserRole.Owner or UserRole.Admin)
                Assert.NotEmpty(DiscountData<DataListResponse<PlatformDiscountSummary>>(await tenant.PlatformDiscountsAsync(new(), default)).Items);
            else await AssertDiscountStatus(403, () => tenant.PlatformDiscountsAsync(new(), default));
            await AssertDiscountStatus(403, () => tenant.PlatformDiscountAsync(created.Id, default));
            await AssertDiscountStatus(403, () => tenant.SavePlatformDiscountAsync(null, Template(), 0, Key(), default));
            await AssertDiscountStatus(403, () => tenant.PlatformDiscountLifecycleAsync(created.Id, new() { ExpectedRevision = 2, State = "configured" }, Key(), default));
            await AssertDiscountStatus(403, () => tenant.DiscountAssignmentsAsync(created.Id, new(), default));
            if (role is UserRole.Owner or UserRole.Admin)
            {
                var own = await CreateTemplateAsync(platform, Template());
                var assigned = await AssignAsync(tenant, own.Id, persona.User.OrganizationId);
                Assert.Equal("inactive", assigned.AssignmentState);
                await AssertDiscountStatus(403, () => tenant.AssignDiscountAsync(own.Id, new() { OrganizationId = Guid.NewGuid() }, Key(), default));
            }
            else await AssertDiscountStatus(403, () => tenant.AssignDiscountAsync(created.Id, new() { OrganizationId = persona.User.OrganizationId }, Key(), default));
            await AssertDiscountStatus(403, () => tenant.UnassignDiscountAsync(created.Id, persona.User.OrganizationId, Key(), default));
        }
    }

    [Fact]
    public async Task DeletedTemplatesLeaveTheListButStayWithAssignedOrganizations()
    {
        using var f = await Fixture.Create(); var actor = await f.AddActor(UserRole.PlatformAdmin, true); var platform = f.For(actor.User, actor.Session);
        var org = f.Actor.OrganizationId;
        var (other, _, _) = await AddOrganizationAsync(f, "B");
        var template = await CreateTemplateAsync(platform);
        await AssignAsync(platform, template.Id, org);
        await platform.ActivateDiscountAsync(org, template.Id, Key(), default);

        var owner = await f.AddActor(UserRole.Owner);
        await AssertDiscountStatus(403, () => f.For(owner.User, owner.Session).DeletePlatformDiscountAsync(template.Id, Key(), default));
        var deleted = DiscountData<PlatformDiscountView>(await platform.DeletePlatformDiscountAsync(template.Id, Key(), default));
        Assert.True(deleted.TemplateDeleted);

        Assert.DoesNotContain(DiscountData<DataListResponse<PlatformDiscountSummary>>(await platform.PlatformDiscountsAsync(new(), default)).Items, x => x.Id == template.Id);
        var kept = Assert.Single(DiscountData<DataListResponse<DiscountSummary>>(await platform.DiscountsAsync(org, new(), default)).Items);
        Assert.Equal((template.Id, "active"), (kept.Id, kept.AssignmentState));
        await AssertDiscountStatus(409, () => platform.AssignDiscountAsync(template.Id, new() { OrganizationId = other.Id }, Key(), default));
        await AssertDiscountStatus(409, () => platform.DeletePlatformDiscountAsync(template.Id, Key(), default));
        await AssertDiscountStatus(409, () => platform.SavePlatformDiscountAsync(template.Id, Template("Changed"), deleted.Revision, Key(), default));
        await platform.DeactivateDiscountAsync(org, template.Id, Key(), default);
    }

    [Fact]
    public async Task AssignmentRejectsDuplicatesArchivedCurrencyMismatchForeignReferencesAndOwnedDiscounts()
    {
        using var f = await Fixture.Create(); var actor = await f.AddActor(UserRole.PlatformAdmin, true); var platform = f.For(actor.User, actor.Session);
        var orgA = f.Actor.OrganizationId;
        var (orgB, _, _) = await AddOrganizationAsync(f, "B");
        var template = await CreateTemplateAsync(platform);

        var assigned = await AssignAsync(platform, template.Id, orgA);
        Assert.Equal(("inactive", "configured", "PKR"), (assigned.AssignmentState, assigned.DiscountState, assigned.Currency));
        await AssertDiscountStatus(409, () => platform.AssignDiscountAsync(template.Id, new() { OrganizationId = orgA }, Key(), default));
        await AssertDiscountStatus(404, () => platform.AssignDiscountAsync(template.Id, new() { OrganizationId = Guid.NewGuid() }, Key(), default));
        await AssertDiscountStatus(400, () => platform.AssignDiscountAsync(template.Id, new() { OrganizationId = Guid.Empty }, Key(), default));
        await AssertDiscountStatus(404, () => platform.AssignDiscountAsync(Guid.NewGuid(), new() { OrganizationId = orgA }, Key(), default));

        // The platform actor's home organization is USD, so a PKR discount cannot be assigned to it.
        var currency = await Assert.ThrowsAsync<FieldValidationException>(() => platform.AssignDiscountAsync(template.Id, new() { OrganizationId = actor.User.OrganizationId }, Key(), default));
        Assert.Contains("organizationId", currency.Errors.Keys);

        // Store IDs belong to one organization; a template naming organization A's store cannot be assigned to B.
        var scoped = Template("Scoped"); scoped.Availability.StoreIds = [f.Store.Id];
        var scopedTemplate = await CreateTemplateAsync(platform, scoped);
        await AssignAsync(platform, scopedTemplate.Id, orgA);
        var foreign = await Assert.ThrowsAsync<FieldValidationException>(() => platform.AssignDiscountAsync(scopedTemplate.Id, new() { OrganizationId = orgB.Id }, Key(), default));
        Assert.Contains("availability.storeIds", foreign.Errors.Keys);
        Assert.False(await f.Context.Set<DiscountOrganizationAssignment>().AnyAsync(x => x.DiscountId == scopedTemplate.Id && x.OrganizationId == orgB.Id));

        var archivedTemplate = await CreateTemplateAsync(platform, Template("Old"));
        await platform.PlatformDiscountLifecycleAsync(archivedTemplate.Id, new() { ExpectedRevision = archivedTemplate.Revision, State = "archived" }, Key(), default);
        await AssertDiscountStatus(409, () => platform.AssignDiscountAsync(archivedTemplate.Id, new() { OrganizationId = orgA }, Key(), default));

        // An organization-owned discount is bound to its organization and is edited only through that organization's routes.
        var owned = DiscountData<DiscountView>(await platform.SaveDiscountAsync(orgA, null, BasicDiscount("Owned"), 0, Key(), default));
        await AssertDiscountStatus(400, () => platform.AssignDiscountAsync(owned.Id, new() { OrganizationId = orgB.Id }, Key(), default));
        await AssertDiscountStatus(409, () => platform.SavePlatformDiscountAsync(owned.Id, Template(), owned.Revision, Key(), default));
        await AssertDiscountStatus(409, () => platform.SaveDiscountAsync(orgA, template.Id, BasicDiscount(), template.Revision, Key(), default));
    }

    [Fact]
    public async Task ActivationStateIsIndependentPerOrganizationAndRespectsOrganizationBoundaries()
    {
        using var f = await Fixture.Create(); var actor = await f.AddActor(UserRole.PlatformAdmin, true); var platform = f.For(actor.User, actor.Session);
        var orgA = f.Actor.OrganizationId;
        var (orgB, ownerB, sessionB) = await AddOrganizationAsync(f, "B");
        var template = await CreateTemplateAsync(platform);
        await AssignAsync(platform, template.Id, orgA); await AssignAsync(platform, template.Id, orgB.Id);

        var ownerA = await f.AddActor(UserRole.Owner); var serviceA = f.For(ownerA.User, ownerA.Session); var serviceB = f.For(ownerB, sessionB);
        var active = DiscountData<AssignmentView>(await serviceA.ActivateDiscountAsync(orgA, template.Id, Key(), default));
        Assert.Equal(("active", "configured"), (active.AssignmentState, active.DiscountState));
        Assert.Equal("active", await AssignmentStateAsync(f, template.Id, orgA));
        Assert.Equal("inactive", await AssignmentStateAsync(f, template.Id, orgB.Id));
        await AssertDiscountStatus(409, () => serviceA.ActivateDiscountAsync(orgA, template.Id, Key(), default));

        // Neither organization can toggle the other's assignment; unassigned and unknown discounts are 404.
        await AssertDiscountStatus(403, () => serviceB.ActivateDiscountAsync(orgA, template.Id, Key(), default));
        await AssertDiscountStatus(403, () => serviceB.DeactivateDiscountAsync(orgA, template.Id, Key(), default));
        await AssertDiscountStatus(404, () => serviceA.ActivateDiscountAsync(orgA, Guid.NewGuid(), Key(), default));
        foreach (var role in new[] { UserRole.Manager, UserRole.Cashier })
        {
            var tenant = await f.AddActor(role);
            await AssertDiscountStatus(403, () => f.For(tenant.User, tenant.Session).ActivateDiscountAsync(orgA, template.Id, Key(), default));
        }

        await serviceB.ActivateDiscountAsync(orgB.Id, template.Id, Key(), default);
        await serviceB.DeactivateDiscountAsync(orgB.Id, template.Id, Key(), default);
        Assert.Equal(("active", "inactive"), (await AssignmentStateAsync(f, template.Id, orgA), await AssignmentStateAsync(f, template.Id, orgB.Id)));
        await AssertDiscountStatus(409, () => serviceB.DeactivateDiscountAsync(orgB.Id, template.Id, Key(), default));

        var assignments = DiscountData<DataListResponse<AssignmentView>>(await platform.DiscountAssignmentsAsync(template.Id, new(), default));
        Assert.Equal(new[] { ("B", "inactive"), ("Organization", "active") }.Order(), assignments.Items.Select(x => (x.OrganizationName, x.AssignmentState)).Order());

        // Removing one assignment leaves the other untouched.
        await platform.UnassignDiscountAsync(template.Id, orgB.Id, Key(), default);
        Assert.Equal("active", await AssignmentStateAsync(f, template.Id, orgA));
        Assert.False(await f.Context.Set<DiscountOrganizationAssignment>().AnyAsync(x => x.OrganizationId == orgB.Id));
        await AssertDiscountStatus(404, () => platform.UnassignDiscountAsync(template.Id, orgB.Id, Key(), default));
        Assert.Equal(1, await f.Context.Set<DiscountConfiguration>().CountAsync());

        // Currency changes would silently break assigned organizations.
        var changed = Template(currency: "USD");
        await AssertDiscountStatus(409, () => platform.SavePlatformDiscountAsync(template.Id, changed, template.Revision, Key(), default));
    }

    [Fact]
    public async Task CheckoutAppliesTemplateOnlyWhenAssignedActiveConfiguredAndNotArchived()
    {
        using var f = await Fixture.Create(); var actor = await f.AddActor(UserRole.PlatformAdmin, true); var platform = f.For(actor.User, actor.Session);
        var org = f.Actor.OrganizationId;
        var (orgB, _, _) = await AddOrganizationAsync(f, "B");
        async Task<long> QuotedDiscountAsync() => Assert.IsType<QuoteView>((await f.Service.QuoteDraftAsync(Guid.NewGuid(), f.Input(), Key(), default)).data).DiscountCents;

        var template = await CreateTemplateAsync(platform);
        Assert.Equal(0, await QuotedDiscountAsync());                         // configured but unassigned
        await AssignAsync(platform, template.Id, org); await AssignAsync(platform, template.Id, orgB.Id);
        Assert.Equal(0, await QuotedDiscountAsync());                         // assigned but inactive
        await platform.ActivateDiscountAsync(org, template.Id, Key(), default);
        Assert.Equal(25, await QuotedDiscountAsync());                        // active
        Assert.Empty(await f.UnitOfWork.AlphaRepository.ExecutableDiscountsAsync(orgB.Id, null, 10, default));
        Assert.Single(await f.UnitOfWork.AlphaRepository.ExecutableDiscountsAsync(org, null, 10, default));

        // A draft saved with the discount must be re-quoted once the organization deactivates or the template stops being executable.
        var (draftId, _) = await QuotedSaveAsync(f, f.Input());
        var cash = Tenders(new TenderInput { Method = AlphaService.CashTender, AmountCents = 225, CashReceivedCents = 225 });
        await platform.DeactivateDiscountAsync(org, template.Id, Key(), default);
        await AssertStatus(409, () => f.Service.CompleteDraftAsync(draftId, cash, Key(), default));
        Assert.Equal(0, await QuotedDiscountAsync());

        await platform.ActivateDiscountAsync(org, template.Id, Key(), default);
        Assert.Equal(25, await QuotedDiscountAsync());
        var edited = DiscountData<PlatformDiscountView>(await platform.SavePlatformDiscountAsync(template.Id, Template(), template.Revision, Key(), default));
        Assert.Equal("draft", edited.State);
        Assert.Equal(0, await QuotedDiscountAsync());                         // editing returns the template to draft for every organization
        var reconfigured = DiscountData<PlatformDiscountView>(await platform.PlatformDiscountLifecycleAsync(template.Id, new() { ExpectedRevision = edited.Revision, State = "configured" }, Key(), default));
        Assert.Equal(25, await QuotedDiscountAsync());

        await platform.PlatformDiscountLifecycleAsync(template.Id, new() { ExpectedRevision = reconfigured.Revision, State = "archived" }, Key(), default);
        Assert.Equal(0, await QuotedDiscountAsync());                         // archived blocks even an active assignment
        Assert.Equal("active", await AssignmentStateAsync(f, template.Id, org));
        // An archived discount can still be deactivated so organizations can clean up.
        Assert.Equal("inactive", DiscountData<AssignmentView>(await platform.DeactivateDiscountAsync(org, template.Id, Key(), default)).AssignmentState);
    }

    [Fact]
    public async Task UnassigningStopsExecutionAndActivationRequiresConfiguredUnarchivedExecutableDiscount()
    {
        using var f = await Fixture.Create(); var actor = await f.AddActor(UserRole.PlatformAdmin, true); var platform = f.For(actor.User, actor.Session);
        var org = f.Actor.OrganizationId;
        var draft = await CreateTemplateAsync(platform, Template("Draft"), configured: false);
        await AssignAsync(platform, draft.Id, org);
        await AssertDiscountStatus(409, () => platform.ActivateDiscountAsync(org, draft.Id, Key(), default));

        var unsupported = Template("Voucher"); unsupported.Benefit = new Shipping();
        var shipping = await CreateTemplateAsync(platform, unsupported);
        await AssignAsync(platform, shipping.Id, org);
        await AssertDiscountStatus(409, () => platform.ActivateDiscountAsync(org, shipping.Id, Key(), default));

        var coupon = await CreateTemplateAsync(platform, WithCoupon(Template("Coupon", method: "coupon"), "SAVE"));
        await AssignAsync(platform, coupon.Id, org);
        await platform.ActivateDiscountAsync(org, coupon.Id, Key(), default);
        // Coupons are unique among templates, and an organization-owned discount may not run the same coupon alongside an active template.
        await AssertDiscountStatus(400, () => platform.SavePlatformDiscountAsync(null, WithCoupon(Template("Coupon 2", method: "coupon"), "SAVE"), 0, Key(), default));
        var ownedInput = Template("Owned coupon", method: "coupon"); ownedInput.Currency = null; WithCoupon(ownedInput, "SAVE");
        var owned = DiscountData<DiscountView>(await platform.SaveDiscountAsync(org, null, ownedInput, 0, Key(), default));
        await platform.DiscountLifecycleAsync(org, owned.Id, new() { ExpectedRevision = 1, State = "configured" }, Key(), default);
        await AssertDiscountStatus(409, () => platform.DiscountLifecycleAsync(org, owned.Id, new() { ExpectedRevision = 2, State = "active" }, Key(), default));

        var archived = await CreateTemplateAsync(platform, Template("Soon archived"));
        await AssignAsync(platform, archived.Id, org);
        await platform.PlatformDiscountLifecycleAsync(archived.Id, new() { ExpectedRevision = archived.Revision, State = "archived" }, Key(), default);
        await AssertDiscountStatus(409, () => platform.ActivateDiscountAsync(org, archived.Id, Key(), default));

        await platform.UnassignDiscountAsync(coupon.Id, org, Key(), default);
        var quote = f.Input(); quote.CouponCode = "SAVE";
        await AssertStatus(400, () => f.Service.QuoteDraftAsync(Guid.NewGuid(), quote, Key(), default));
    }

    private static ConfigurationInput WithCoupon(ConfigurationInput input, string coupon) { input.Application.Coupon = coupon; return input; }

    [Fact]
    public async Task OrganizationOwnedDiscountsKeepWorkingThroughTheirAssignment()
    {
        using var f = await Fixture.Create(); var actor = await f.AddActor(UserRole.PlatformAdmin, true); var platform = f.For(actor.User, actor.Session);
        var org = f.Actor.OrganizationId;
        var saved = DiscountData<DiscountView>(await platform.SaveDiscountAsync(org, null, Automatic(new Percentage { BasisPoints = 1000 }), 0, Key(), default));
        Assert.Equal(("draft", "draft", "inactive"), (saved.State, saved.DiscountState, saved.AssignmentState));
        Assert.Equal("inactive", await AssignmentStateAsync(f, saved.Id, org));
        await platform.DiscountLifecycleAsync(org, saved.Id, new() { ExpectedRevision = 1, State = "configured" }, Key(), default);
        var active = DiscountData<DiscountView>(await platform.DiscountLifecycleAsync(org, saved.Id, new() { ExpectedRevision = 2, State = "active" }, Key(), default));
        Assert.Equal(("active", "configured", "active", true), (active.State, active.DiscountState, active.AssignmentState, active.Readiness.Executable));

        var directory = DiscountData<DataListResponse<DiscountSummary>>(await platform.DiscountsAsync(org, new(), default));
        var summary = Assert.Single(directory.Items);
        Assert.Equal(("active", true, "configured", "active"), (summary.State, summary.Executable, summary.DiscountState, summary.AssignmentState));
        var quote = Assert.IsType<QuoteView>((await f.Service.QuoteDraftAsync(Guid.NewGuid(), f.Input(), Key(), default)).data);
        Assert.Equal(25, quote.DiscountCents);

        var paused = DiscountData<DiscountView>(await platform.DiscountLifecycleAsync(org, saved.Id, new() { ExpectedRevision = 2, State = "paused" }, Key(), default));
        Assert.Equal(("configured", "inactive"), (paused.State, paused.AssignmentState));
        Assert.Equal(0, Assert.IsType<QuoteView>((await f.Service.QuoteDraftAsync(Guid.NewGuid(), f.Input(), Key(), default)).data).DiscountCents);

        // Templates are shared, so their lifecycle is not editable through one organization's legacy route.
        var template = await CreateTemplateAsync(platform);
        await AssignAsync(platform, template.Id, org);
        await AssertDiscountStatus(409, () => platform.DiscountLifecycleAsync(org, template.Id, new() { ExpectedRevision = template.Revision, State = "archived" }, Key(), default));
        var activated = DiscountData<DiscountView>(await platform.DiscountLifecycleAsync(org, template.Id, new() { ExpectedRevision = template.Revision, State = "active" }, Key(), default));
        Assert.Equal("active", activated.State);
        Assert.Equal(template.Id, DiscountData<DiscountView>(await platform.DiscountAsync(org, template.Id, default)).Id);
        await AssertDiscountStatus(404, () => platform.DiscountAsync(org, Guid.NewGuid(), default));
    }

    [Fact]
    public async Task ListsPaginateSearchAndShowOnlyAssignedDiscountsPerOrganization()
    {
        using var f = await Fixture.Create(); var actor = await f.AddActor(UserRole.PlatformAdmin, true); var platform = f.For(actor.User, actor.Session);
        var orgA = f.Actor.OrganizationId;
        var (orgB, ownerB, sessionB) = await AddOrganizationAsync(f, "B");
        var first = await CreateTemplateAsync(platform, Template("Alpha")); var second = await CreateTemplateAsync(platform, Template("Beta")); await CreateTemplateAsync(platform, Template("Gamma"));
        await AssignAsync(platform, first.Id, orgA); await AssignAsync(platform, second.Id, orgA); await AssignAsync(platform, second.Id, orgB.Id);
        await platform.ActivateDiscountAsync(orgA, second.Id, Key(), default);

        var page = DiscountData<DataListResponse<PlatformDiscountSummary>>(await platform.PlatformDiscountsAsync(new() { CurrentPage = 2, PageSize = 2 }, default));
        Assert.Equal((3, 2, 2), (page.TotalCount, page.CurrentPage, page.PageSize)); Assert.Equal(["Gamma"], page.Items.Select(x => x.Name));
        var all = DiscountData<DataListResponse<PlatformDiscountSummary>>(await platform.PlatformDiscountsAsync(new DiscountTemplatePagination { IsAllRecord = true, CurrentPage = 2, PageSize = 1, SearchString = "a" }, default));
        Assert.Equal((3, 1, 3), (all.TotalCount, all.CurrentPage, all.PageSize));
        Assert.Equal(["Alpha", "Beta", "Gamma"], all.Items.Select(x => x.Name));
        var empty = DiscountData<DataListResponse<PlatformDiscountSummary>>(await platform.PlatformDiscountsAsync(new DiscountTemplatePagination { IsAllRecord = true, SearchString = "missing" }, default));
        Assert.Equal((0, 1, 0), (empty.TotalCount, empty.CurrentPage, empty.PageSize));
        var beta = Assert.Single(DiscountData<DataListResponse<PlatformDiscountSummary>>(await platform.PlatformDiscountsAsync(new() { SearchString = "bet" }, default)).Items);
        Assert.Null(beta.OwnerOrganizationId);
        var organizations = DiscountData<DataListResponse<AssignmentView>>(await platform.DiscountAssignmentsAsync(second.Id, new() { PageSize = 1, CurrentPage = 2 }, default));
        Assert.Equal((2, 1), (organizations.TotalCount, organizations.Items.Count));
        await AssertDiscountStatus(404, () => platform.DiscountAssignmentsAsync(Guid.NewGuid(), new(), default));

        var forB = DiscountData<DataListResponse<DiscountSummary>>(await f.For(ownerB, sessionB).DiscountsAsync(orgB.Id, new(), default));
        Assert.Equal(["Beta"], forB.Items.Select(x => x.Name)); Assert.False(Assert.Single(forB.Items).Executable);
        var forA = DiscountData<DataListResponse<DiscountSummary>>(await platform.DiscountsAsync(orgA, new() { PageSize = 1 }, default));
        Assert.Equal((2, 1), (forA.TotalCount, forA.Items.Count));
        await AssertDiscountStatus(403, () => f.For(ownerB, sessionB).DiscountsAsync(orgA, new(), default));
        await AssertDiscountStatus(404, () => platform.PlatformDiscountAsync(Guid.NewGuid(), default));
    }

    [Fact]
    public async Task AssignmentMutationsAreIdempotentRevisionProtectedAndAudited()
    {
        using var f = await Fixture.Create(); var actor = await f.AddActor(UserRole.PlatformAdmin, true); var platform = f.For(actor.User, actor.Session);
        var org = f.Actor.OrganizationId; var template = await CreateTemplateAsync(platform);
        var key = Key(); var request = new DiscountAssignmentInput { OrganizationId = org };
        var first = DiscountData<AssignmentView>(await platform.AssignDiscountAsync(template.Id, request, key, default));
        var replay = DiscountData<AssignmentView>(await platform.AssignDiscountAsync(template.Id, request, key, default));
        Assert.Equal(first.DiscountId, replay.DiscountId);
        Assert.Single(await f.Context.Set<DiscountOrganizationAssignment>().ToListAsync());
        await AssertDiscountStatus(409, () => platform.AssignDiscountAsync(template.Id, new() { OrganizationId = Guid.NewGuid() }, key, default));
        await AssertDiscountStatus(400, () => platform.AssignDiscountAsync(template.Id, new(), Key(), default));
        await AssertDiscountStatus(400, () => platform.AssignDiscountAsync(template.Id, request, "not-a-uuid", default));

        var activateKey = Key();
        await platform.ActivateDiscountAsync(org, template.Id, activateKey, default);
        await platform.ActivateDiscountAsync(org, template.Id, activateKey, default);
        Assert.Equal(2, (await f.Context.Set<DiscountOrganizationAssignment>().AsNoTracking().SingleAsync()).Revision);
        await platform.DeactivateDiscountAsync(org, template.Id, Key(), default);
        Assert.Equal(3, (await f.Context.Set<DiscountOrganizationAssignment>().AsNoTracking().SingleAsync()).Revision);

        // Stale lifecycle/update revisions are rejected, and history is immutable and paginated.
        await AssertDiscountStatus(409, () => platform.PlatformDiscountLifecycleAsync(template.Id, new() { ExpectedRevision = 1, State = "archived" }, Key(), default));
        var history = DiscountData<DataListResponse<VersionView>>(await platform.PlatformDiscountHistoryAsync(template.Id, new() { PageSize = 1 }, default));
        Assert.Equal((2, 1, 2L), (history.TotalCount, history.Items.Count, history.Items[0].Revision));
        await AssertDiscountStatus(400, () => platform.PlatformDiscountHistoryAsync(template.Id, new() { SearchString = "x" }, default));

        var actions = await f.Context.Set<AuditEvent>().Where(x => x.OrganizationId == org).Select(x => x.Action).ToListAsync();
        Assert.Contains("Alpha.Discount.Assigned", actions); Assert.Contains("Alpha.Discount.Activated", actions); Assert.Contains("Alpha.Discount.Deactivated", actions);
        await platform.UnassignDiscountAsync(template.Id, org, Key(), default);
        Assert.Contains("Alpha.Discount.Unassigned", await f.Context.Set<AuditEvent>().Where(x => x.OrganizationId == org).Select(x => x.Action).ToListAsync());
    }
}
