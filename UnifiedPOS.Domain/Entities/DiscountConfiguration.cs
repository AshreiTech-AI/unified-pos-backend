namespace UnifiedPOS.Domain.Entities;

// A reusable discount template. OrganizationId is set only for discounts created before templates existed:
// their product/category/store references are FK-enforced for that organization, so they can only be assigned to it.
public sealed class DiscountConfiguration : Entity
{
    public Guid? OrganizationId { get; set; }
    public string Name { get; set; } = "";
    public string Currency { get; set; } = "";
    public string Type { get; set; } = "";
    // Template lifecycle: draft | configured | archived. Per-organization execution is DiscountOrganizationAssignment.State.
    public string State { get; set; } = "draft";
    public long Revision { get; set; } = 1;
    public string? Coupon { get; set; }
    public string ConfigurationJson { get; set; } = "";
    public Guid? CreatedBy { get; set; }
    // Removed from the template list; organizations that already have it keep it.
    public DateTime? TemplateDeletedOn { get; set; }
}
