using Microsoft.AspNetCore.Mvc;
using UnifiedPOS.Application.Common;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.ReturnDTO;

namespace UnifiedPOS.API.Controllers;

public sealed partial class AlphaController
{
    [EndpointDescription("How many days after a sale a refund or exchange can be started, and how long a voucher lasts.")]
    [ProducesResponseType(typeof(Envelope<ReturnPolicyView>), 200)]
    [HttpGet("organizations/{organizationId:guid}/return-policy")]
    public Task<ResponseMessage> ReturnPolicy(Guid organizationId, CancellationToken ct) => service.ReturnPolicyAsync(organizationId, ct);

    [EndpointDescription("Owner/Admin or PlatformAdmin changes the return days.")]
    [ProducesResponseType(typeof(Envelope<ReturnPolicyView>), 200)]
    [HttpPut("organizations/{organizationId:guid}/return-policy")]
    public Task<ResponseMessage> SaveReturnPolicy(Guid organizationId, ReturnPolicyInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.SaveReturnPolicyAsync(organizationId, model, key, ct);

    [EndpointDescription("Owner/Admin or selected-store Manager issues a refund or exchange voucher for items on a receipt. Nothing is refunded until a cashier redeems it.")]
    [ProducesResponseType(typeof(Envelope<VoucherView>), 200)]
    [HttpPost("stores/{storeId:guid}/receipts/{receiptNumber:long}/vouchers")]
    public Task<ResponseMessage> IssueVoucher(Guid storeId, long receiptNumber, VoucherInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.IssueVoucherAsync(storeId, receiptNumber, model, key, ct);

    [EndpointDescription("Return vouchers, newest first. A Manager sees the selected store.")]
    [ProducesResponseType(typeof(Envelope<DataListResponse<VoucherView>>), 200)]
    [HttpGet("organizations/{organizationId:guid}/vouchers")]
    public Task<ResponseMessage> Vouchers(Guid organizationId, [FromQuery] Guid? storeId, [FromQuery] Pagination page, CancellationToken ct) => service.VouchersAsync(organizationId, storeId, page, ct);

    [HttpPost("vouchers/{id:guid}/cancel")]
    [ProducesResponseType(typeof(Envelope<VoucherView>), 200)]
    public Task<ResponseMessage> CancelVoucher(Guid id, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.CancelVoucherAsync(id, key, ct);

    [EndpointDescription("Cashier looks up a voucher of their assigned store by its number.")]
    [ProducesResponseType(typeof(Envelope<VoucherView>), 200)]
    [HttpGet("stores/{storeId:guid}/vouchers/{code:length(8)}")]
    public Task<ResponseMessage> VoucherByCode(Guid storeId, string code, CancellationToken ct) => service.VoucherByCodeAsync(storeId, code, ct);

    [EndpointDescription("Cashier confirms the items are received: records the cash refund, adjusts stock and loyalty points, and closes the voucher.")]
    [ProducesResponseType(typeof(Envelope<VoucherRedemptionView>), 200)]
    [HttpPost("stores/{storeId:guid}/vouchers/{code:length(8)}/redeem")]
    public Task<ResponseMessage> RedeemVoucher(Guid storeId, string code, VoucherRedeemInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.RedeemVoucherAsync(storeId, code, model, key, ct);
}
