using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UnifiedPOS.Application.Common;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.DiscountDTO;

namespace UnifiedPOS.API.Controllers;

public sealed partial class AlphaController
{
    [Authorize(Roles = "PlatformAdmin,Owner,Admin")]
    [HttpGet("platform/discounts")]
    [EndpointDescription("Platform discount templates; deleted ones are not listed. Standard pagination and case-insensitive name search; isAllRecord=true returns all matches. Includes archived templates. PlatformAdmin and organization Owner/Admin may list.")]
    [ProducesResponseType(typeof(Envelope<DataListResponse<PlatformDiscountSummary>>), 200)]
    public Task<ResponseMessage> PlatformDiscounts([FromQuery] DiscountTemplatePagination page, CancellationToken ct) => service.PlatformDiscountsAsync(page, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [RequestSizeLimit(256 * 1024)]
    [HttpPost("platform/discounts")]
    [EndpointDescription("Create a draft discount template without choosing an organization. currency is required and must match an organization's currency before it can be assigned. Nothing executes until the template is configured, assigned and activated for an organization. Requires UUID Idempotency-Key.")]
    [ProducesResponseType(typeof(Envelope<PlatformDiscountView>), 200)]
    public Task<ResponseMessage> CreatePlatformDiscount(ConfigurationInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.SavePlatformDiscountAsync(null, model, 0, key, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [HttpGet("platform/discounts/{discountId:guid}")]
    [ProducesResponseType(typeof(Envelope<PlatformDiscountView>), 200)]
    public Task<ResponseMessage> PlatformDiscount(Guid discountId, CancellationToken ct) => service.PlatformDiscountAsync(discountId, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [RequestSizeLimit(256 * 1024)]
    [HttpPut("platform/discounts/{discountId:guid}")]
    [EndpointDescription("Replace the complete configuration with expectedRevision. Saving returns the template to draft, which stops it executing in every organization until it is configured again. Archived templates cannot change; currency cannot change while assigned.")]
    [ProducesResponseType(typeof(Envelope<PlatformDiscountView>), 200)]
    public Task<ResponseMessage> UpdatePlatformDiscount(Guid discountId, UpdateInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.SavePlatformDiscountAsync(discountId, model.Configuration, model.ExpectedRevision, key, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [HttpDelete("platform/discounts/{discountId:guid}")]
    [EndpointDescription("Delete a template from the template list. Organizations that already have it keep their assignment and it keeps working for them; it cannot be edited or assigned again. Requires UUID Idempotency-Key.")]
    [ProducesResponseType(typeof(Envelope<PlatformDiscountView>), 200)]
    public Task<ResponseMessage> DeletePlatformDiscount(Guid discountId, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.DeletePlatformDiscountAsync(discountId, key, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [HttpPost("platform/discounts/{discountId:guid}/lifecycle")]
    [EndpointDescription("Revision-controlled template lifecycle: draft, configured or archived. Configured means ready to be activated by organizations; archived is terminal, blocks every organization and preserves assignments and history.")]
    [ProducesResponseType(typeof(Envelope<PlatformDiscountView>), 200)]
    public Task<ResponseMessage> PlatformDiscountLifecycle(Guid discountId, TemplateLifecycleInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.PlatformDiscountLifecycleAsync(discountId, model, key, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [HttpGet("platform/discounts/{discountId:guid}/versions")]
    [EndpointDescription("Immutable configuration snapshots, newest revision first. Standard page bounds; searchString is not supported on history.")]
    [ProducesResponseType(typeof(Envelope<DataListResponse<VersionView>>), 200)]
    public Task<ResponseMessage> PlatformDiscountVersions(Guid discountId, [FromQuery] Pagination page, CancellationToken ct) => service.PlatformDiscountHistoryAsync(discountId, page, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [HttpGet("platform/discounts/{discountId:guid}/organizations")]
    [EndpointDescription("Organizations the discount is assigned to, with each organization's own assignment state. Standard pagination and case-insensitive organization-name search.")]
    [ProducesResponseType(typeof(Envelope<DataListResponse<AssignmentView>>), 200)]
    public Task<ResponseMessage> DiscountOrganizations(Guid discountId, [FromQuery] Pagination page, CancellationToken ct) => service.DiscountAssignmentsAsync(discountId, page, ct);

    [Authorize(Roles = "PlatformAdmin,Owner,Admin")]
    [HttpPost("platform/discounts/{discountId:guid}/organizations")]
    [EndpointDescription("Assign the discount to one organization; the assignment starts inactive. 409 for duplicates and archived discounts; 400 for currency mismatch, another organization's discount, or store/category/product references outside the organization. Requires UUID Idempotency-Key.")]
    [ProducesResponseType(typeof(Envelope<AssignmentView>), 200)]
    public Task<ResponseMessage> AssignDiscount(Guid discountId, DiscountAssignmentInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.AssignDiscountAsync(discountId, model, key, ct);

    [Authorize(Roles = "PlatformAdmin")]
    [HttpDelete("platform/discounts/{discountId:guid}/organizations/{organizationId:guid}")]
    [EndpointDescription("Remove the assignment for one organization only. The discount stops applying there immediately; open drafts must re-quote. Returns the removed assignment. Requires UUID Idempotency-Key.")]
    [ProducesResponseType(typeof(Envelope<AssignmentView>), 200)]
    public Task<ResponseMessage> UnassignDiscount(Guid discountId, Guid organizationId, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.UnassignDiscountAsync(discountId, organizationId, key, ct);

    [Authorize(Roles = "PlatformAdmin,Owner,Admin")]
    [HttpPost("organizations/{organizationId:guid}/discounts/{discountId:guid}/activate")]
    [EndpointDescription("Activate an assigned, configured discount for this organization only. PlatformAdmin any organization; Owner/Admin own organization. 404 when unassigned; 409 when archived, not configured, already active or not executable; 400 for currency or reference mismatch. Requires UUID Idempotency-Key.")]
    [ProducesResponseType(typeof(Envelope<AssignmentView>), 200)]
    public Task<ResponseMessage> ActivateDiscount(Guid organizationId, Guid discountId, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.ActivateDiscountAsync(organizationId, discountId, key, ct);

    [Authorize(Roles = "PlatformAdmin,Owner,Admin")]
    [HttpPost("organizations/{organizationId:guid}/discounts/{discountId:guid}/deactivate")]
    [EndpointDescription("Deactivate the discount for this organization only; other organizations are unaffected. PlatformAdmin any organization; Owner/Admin own organization. Requires UUID Idempotency-Key.")]
    [ProducesResponseType(typeof(Envelope<AssignmentView>), 200)]
    public Task<ResponseMessage> DeactivateDiscount(Guid organizationId, Guid discountId, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.DeactivateDiscountAsync(organizationId, discountId, key, ct);
}
