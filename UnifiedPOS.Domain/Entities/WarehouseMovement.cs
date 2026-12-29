namespace UnifiedPOS.Domain.Entities;

/// <summary>Immutable warehouse ledger entry. StoreId names the receiving store of a transfer.</summary>
public class WarehouseMovement : Entity
{
    public Guid OrganizationId { get; set; }
    public Guid ProductId { get; set; }
    public int QuantityDelta { get; set; }
    public int ResultingOnHand { get; set; }
    public string Reason { get; set; } = "";
    public string Note { get; set; } = "";
    public Guid ActorId { get; set; }
    public Guid? StoreId { get; set; }
}
