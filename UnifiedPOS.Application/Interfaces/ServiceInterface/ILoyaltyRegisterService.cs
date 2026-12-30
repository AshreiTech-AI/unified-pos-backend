using UnifiedPOS.Application.LoyaltyProgram;

namespace UnifiedPOS.Application.Interfaces.ServiceInterface
{
    /// <summary>The register side of the loyalty program: identify the member, quote, commit and void a sale.</summary>
    public interface ILoyaltyRegisterService
    {
        Task<MemberLookup> LookupAsync(string? memberCode, string? phone, CancellationToken ct);
        Task<MemberLookup> EnrollAsync(Guid customerId, CancellationToken ct);
        Task<SaleQuote> QuoteAsync(SaleInput input, CancellationToken ct);
        Task<SaleResult> CommitAsync(CommitSaleInput input, CancellationToken ct);

        /// <summary>Records a sale inside the caller's transaction, so it commits or rolls back with the POS sale.</summary>
        Task<SaleResult> RecordWithinAsync(CommitSaleInput input, CancellationToken ct);
        /// <summary>
        /// Takes back earned and gives back redeemed points for the refunded share of a POS sale, inside the caller's
        /// transaction. Amounts are shelf-price totals: already refunded, refunded now, and the whole sale.
        /// </summary>
        Task<(int Reversed, int Restored)> RefundWithinAsync(Guid storeId, string posRef, long refundedCents, long nowCents, long wholeCents, CancellationToken ct);
        Task<VoidResult> VoidAsync(Guid transactionId, CancellationToken ct);

        /// <summary>A store's sales on one local date (today if omitted), newest first; the caller's own store when none is given.</summary>
        Task<IReadOnlyList<SaleSummary>> ListForStoreAsync(Guid? storeId, DateOnly? localDate, CancellationToken ct, int skip = 0, int take = int.MaxValue);
    }
}
