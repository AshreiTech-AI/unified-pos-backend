namespace UnifiedPOS.Domain.Entities;

// Explicit, persisted link between a discount template and one organization. State is independent per organization.
public sealed class DiscountOrganizationAssignment : Entity
{
    public Guid DiscountId { get; set; }
    public Guid OrganizationId { get; set; }
    // inactive | active
    public string State { get; set; } = "inactive";
    public long Revision { get; set; } = 1;
}
