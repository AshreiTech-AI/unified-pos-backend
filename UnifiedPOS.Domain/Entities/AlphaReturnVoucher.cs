namespace UnifiedPOS.Domain.Entities;

// An administrator's or manager's permission to take items back. Money, points and stock move only when a
// cashier receives the items and redeems it.
public class AlphaReturnVoucher : Entity
{
    public Guid OrganizationId { get; set; }
    public Guid StoreId { get; set; }
    public Guid SaleId { get; set; }
    public long SaleReceiptNumber { get; set; }
    public string Code { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Currency { get; set; } = "";
    public long AmountCents { get; set; }
    public string LinesJson { get; set; } = "[]";
    public string Reason { get; set; } = "";
    // Issued although the return window had passed or an item is not normally returnable.
    public bool IsException { get; set; }
    public string Status { get; set; } = "";
    public DateTime ExpiresOn { get; set; }
    public long Revision { get; set; } = 1;
    public Guid IssuedById { get; set; }
    public Guid? RedeemedById { get; set; }
    public DateTime? RedeemedOn { get; set; }
    public Guid? RefundId { get; set; }
}
