using Microsoft.AspNetCore.Mvc;
using UnifiedPOS.Application.Common;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.OperationsDTO;
using static UnifiedPOS.Application.DTOs.RefundRequestDTO;

namespace UnifiedPOS.API.Controllers;

public sealed partial class AlphaController
{
    [EndpointDescription("Find a completed sale by receipt number within an authorized store and return refundable quantities and revision.")]
    [ProducesResponseType(typeof(Envelope<SaleRefundsView>), 200)]
    [HttpGet("stores/{storeId:guid}/receipts/{receiptNumber:long}/refundable")]
    public Task<ResponseMessage> RefundableReceipt(Guid storeId, long receiptNumber, CancellationToken ct) => service.RefundableReceiptAsync(storeId, receiptNumber, ct);

    [EndpointDescription("Cashier directly refunds selected lines from a completed receipt in their assigned store. No payment gateway or stock update is performed.")]
    [ProducesResponseType(typeof(Envelope<RefundView>), 200)]
    [HttpPost("stores/{storeId:guid}/receipts/{receiptNumber:long}/refunds")]
    public Task<ResponseMessage> RefundReceiptSale(Guid storeId, long receiptNumber, RefundInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.RefundReceiptSaleAsync(storeId, receiptNumber, model, key, ct);

    [EndpointDescription("Cashier asks a manager to approve a refund for an item with a problem, in their assigned store. Nothing is refunded until approval. One pending request per sale.")]
    [ProducesResponseType(typeof(Envelope<RefundRequestView>), 200)]
    [HttpPost("stores/{storeId:guid}/receipts/{receiptNumber:long}/refund-requests")]
    public Task<ResponseMessage> RequestRefund(Guid storeId, long receiptNumber, RefundRequestInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.RequestRefundAsync(storeId, receiptNumber, model, key, ct);

    [HttpGet("organizations/{organizationId:guid}/refunds")]
    [ProducesResponseType(typeof(Envelope<DataListResponse<UnifiedPOS.Application.DTOs.OperationsDTO.RefundListItemView>>), 200)]
    public Task<ResponseMessage> RefundList(Guid organizationId, [FromQuery] Guid? storeId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] bool exchangesOnly, [FromQuery] Pagination page, CancellationToken ct) => service.RefundListAsync(organizationId, storeId, from, to, exchangesOnly, page, ct);

    [EndpointDescription("Refund approval requests, newest first. Owner/Admin and PlatformAdmin (read only) see the organization, Manager the selected store, Cashier only their own.")]
    [ProducesResponseType(typeof(Envelope<DataListResponse<RefundRequestView>>), 200)]
    [HttpGet("organizations/{organizationId:guid}/refund-requests")]
    public Task<ResponseMessage> RefundRequests(Guid organizationId, [FromQuery] Guid? storeId, [FromQuery] string? status, [FromQuery] Pagination page, CancellationToken ct) => service.RefundRequestsAsync(organizationId, storeId, status, page, ct);

    [EndpointDescription("Approve a pending request: records the refund and stock movement in the same transaction. Owner/Admin or selected-store Manager.")]
    [ProducesResponseType(typeof(Envelope<RefundRequestView>), 200)]
    [HttpPost("refund-requests/{id:guid}/approve")]
    public Task<ResponseMessage> ApproveRefundRequest(Guid id, RefundApprovalInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.ApproveRefundRequestAsync(id, model, key, ct);

    [EndpointDescription("Reject a pending request with a note. Same roles as approval.")]
    [ProducesResponseType(typeof(Envelope<RefundRequestView>), 200)]
    [HttpPost("refund-requests/{id:guid}/reject")]
    public Task<ResponseMessage> RejectRefundRequest(Guid id, RefundRejectionInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.RejectRefundRequestAsync(id, model, key, ct);

    [EndpointDescription("Refund state of a completed sale: refundable quantities per line, refunded total and the refund revision to send as expectedRevision. Same read scope as the sale.")]
    [ProducesResponseType(typeof(Envelope<SaleRefundsView>), 200)]
    [HttpGet("sales/{id:guid}/refunds")] public Task<ResponseMessage> SaleRefunds(Guid id, CancellationToken ct) => service.SaleRefundsAsync(id, ct);

    [EndpointDescription("Partial or full line refund of a completed sale. Owner/Admin or selected-store Manager; PlatformAdmin and Cashier 403. Does not update stock or require a cash drawer. The sale itself stays immutable.")]
    [ProducesResponseType(typeof(Envelope<RefundView>), 200)]
    [HttpPost("sales/{id:guid}/refunds")] public Task<ResponseMessage> RefundSale(Guid id, RefundInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.RefundSaleAsync(id, model, key, ct);

    [EndpointDescription("Void (full reversal) of a completed sale with no prior refunds. Same roles as refunds; no cash drawer is required.")]
    [ProducesResponseType(typeof(Envelope<RefundView>), 200)]
    [HttpPost("sales/{id:guid}/void")] public Task<ResponseMessage> VoidSale(Guid id, VoidInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.VoidSaleAsync(id, model, key, ct);

    [EndpointDescription("Structured refund or void receipt. Same read scope as the original sale. Not a fiscal document.")]
    [ProducesResponseType(typeof(Envelope<RefundReceiptView>), 200)]
    [HttpGet("refunds/{id:guid}/receipt")] public Task<ResponseMessage> RefundReceipt(Guid id, CancellationToken ct) => service.RefundReceiptAsync(id, ct);
}
