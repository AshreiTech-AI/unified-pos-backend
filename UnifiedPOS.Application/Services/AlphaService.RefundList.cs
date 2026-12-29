using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    public async Task<ResponseMessage> RefundListAsync(Guid organizationId, Guid? storeId, DateTime? from, DateTime? to, bool exchangesOnly, Pagination page, CancellationToken ct)
    {
        if (request.Role == UserRole.Cashier) throw PosException.Forbidden();
        await OrganizationScopeAsync(organizationId, ct);
        var store = request.Role == UserRole.Manager ? await SelectedStoreAsync(ct) : storeId;
        if (store.HasValue) await StoreScopeAsync(organizationId, store.Value, false, ct);
        return ResponseMessage.Ok(await Repository.RefundListAsync(organizationId, store, from?.ToUniversalTime(), to?.ToUniversalTime(), exchangesOnly, page, ct));
    }

    // An exchange names a refund of the same store that no other completed sale has used.
    private async Task ConfirmExchangeAsync(Guid? refundId, Guid draftId, Guid storeId, CancellationToken ct)
    {
        if (refundId is not Guid id) return;
        if (!await Repository.AnyAsync<AlphaRefund>(x => x.Id == id && x.OrganizationId == OrgId && x.StoreId == storeId && x.Kind == RefundKind, ct))
            throw PosException.Invalid("This exchange does not match a refund from this store.");
        if (await Repository.AnyAsync<CheckoutDraft>(x => x.ExchangeRefundId == id && x.Id != draftId && x.CompletedOn != null, ct))
            throw PosException.Conflict("That refund has already been exchanged. Cancel the exchange to continue.");
    }
}
