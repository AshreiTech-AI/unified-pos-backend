using System.ComponentModel.DataAnnotations;

namespace UnifiedPOS.Application.DTOs;

public static class RefundRequestDTO
{
    public class RefundRequestLineInput
    {
        public Guid LineId { get; set; }
        [Range(1, 999)] public int Quantity { get; set; }
    }

    public class RefundRequestInput
    {
        [Required, MinLength(1), MaxLength(100)] public RefundRequestLineInput[] Lines { get; set; } = [];
        [Required, StringLength(200, MinimumLength = 3)] public string Issue { get; set; } = "";
        [Required, RegularExpression("^(cash|card-external)$")] public string Method { get; set; } = "cash";
    }

    public class RefundDispositionInput
    {
        public Guid LineId { get; set; }
        [RegularExpression("^(restock|discard)$")] public string? Disposition { get; set; }
    }

    public class RefundApprovalInput
    {
        [Range(1, long.MaxValue)] public long ExpectedRevision { get; set; }
        [MaxLength(100)] public RefundDispositionInput[] Lines { get; set; } = [];
        [StringLength(200)] public string? Note { get; set; }
    }

    public class RefundRejectionInput
    {
        [Range(1, long.MaxValue)] public long ExpectedRevision { get; set; }
        [Required, StringLength(200, MinimumLength = 3)] public string Note { get; set; } = "";
    }

    public record RefundRequestLineView(Guid LineId, string Name, string Sku, int Quantity);
    public record RefundRequestView(Guid Id, Guid StoreId, string StoreName, Guid SaleId, long SaleReceiptNumber, Guid RequestedById, string RequestedByName,
        string Currency, string Method, string Issue, RefundRequestLineView[] Lines, string Status, long Revision, DateTime CreatedAt,
        string? DecidedByName, DateTime? DecidedAt, string? DecisionNote, Guid? RefundId);
    public record RefundRequestRecord(Domain.Entities.AlphaRefundRequest Request, string StoreName, string RequestedByName, string? DecidedByName);
}
