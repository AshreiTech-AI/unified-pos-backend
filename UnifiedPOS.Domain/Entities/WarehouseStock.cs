namespace UnifiedPOS.Domain.Entities;

/// <summary>Quantity an organization holds centrally, before it is divided between stores.</summary>
public class WarehouseStock : Entity
{
    public Guid OrganizationId { get; set; }
    public Guid ProductId { get; set; }
    public int Quantity { get; set; }
}
