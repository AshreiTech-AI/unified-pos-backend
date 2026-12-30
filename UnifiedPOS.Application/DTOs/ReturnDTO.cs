using System.ComponentModel.DataAnnotations;
using static UnifiedPOS.Application.DTOs.OperationsDTO;

namespace UnifiedPOS.Application.DTOs;

public static class ReturnDTO
{
    public record ReturnPolicyView(int RefundDays, int ExchangeDays, int VoucherDays);

    public class ReturnPolicyInput
    {
        [Range(0, 365)] public int RefundDays { get; set; }
        [Range(0, 365)] public int ExchangeDays { get; set; }
        [Range(1, 365)] public int VoucherDays { get; set; }
    }

    public class VoucherLineInput
    {
        public Guid LineId { get; set; }
        public int Quantity { get; set; }
    }

    public class VoucherInput
    {
        [Required] public string Kind { get; set; } = "";
        [Required, MinLength(1), MaxLength(100)] public VoucherLineInput[] Lines { get; set; } = [];
        [Required, StringLength(200)] public string Reason { get; set; } = "";
        // Allow it although the window has passed or an item is not normally returnable.
        public bool Exception { get; set; }
    }

    public class VoucherReceiveLine
    {
        public Guid LineId { get; set; }
        public string? Disposition { get; set; }
    }

    public class VoucherRedeemInput
    {
        [Required, MinLength(1), MaxLength(100)] public VoucherReceiveLine[] Lines { get; set; } = [];
    }

    public record VoucherLineView(Guid LineId, string Name, string Sku, int Quantity);

    public record VoucherView(Guid Id, Guid StoreId, string StoreName, Guid SaleId, long SaleReceiptNumber, string Code, string Kind,
        string Currency, long AmountCents, VoucherLineView[] Lines, string Reason, bool Exception, string Status, DateTime ExpiresAt,
        DateTime CreatedAt, string IssuedByName, string? RedeemedByName, DateTime? RedeemedAt, Guid? RefundId, bool CreditUsed = false);

    public record VoucherRedemptionView(VoucherView Voucher, RefundView Refund);
}
