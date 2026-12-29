namespace UnifiedPOS.Domain.Entities;

// A cashier's request to refund an item that has a problem. Nothing is refunded until a manager or administrator approves it.
public class AlphaRefundRequest : Entity
{
    public Guid OrganizationId { get; set; }
    public Guid StoreId { get; set; }
    public Guid SaleId { get; set; }
    public long SaleReceiptNumber { get; set; }
    public Guid RequestedById { get; set; }
    public string Currency { get; set; } = "";
    public string Method { get; set; } = "";
    public string Issue { get; set; } = "";
    // Requested sale lines and quantities as they were when the request was raised.
    public string LinesJson { get; set; } = "[]";
    public string Status { get; set; } = "";
    public long Revision { get; set; } = 1;
    public Guid? DecidedById { get; set; }
    public DateTime? DecidedOn { get; set; }
    public string? DecisionNote { get; set; }
    public Guid? RefundId { get; set; }
}
