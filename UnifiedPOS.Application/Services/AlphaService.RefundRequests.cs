using System.Text.Json;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.OperationsDTO;
using static UnifiedPOS.Application.DTOs.RefundRequestDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    public const string PendingRequest = "pending";
    public const string ApprovedRequest = "approved";
    public const string RejectedRequest = "rejected";

    public Task<ResponseMessage> RequestRefundAsync(Guid storeId, long receiptNumber, RefundRequestInput model, string key, CancellationToken ct) => MutateAsync("Alpha.RefundRequest.Create", key, new { storeId, receiptNumber, model }, async () =>
    {
        if (request.Role != UserRole.Cashier) throw PosException.Forbidden();
        if (receiptNumber <= 0) throw PosException.Invalid("Receipt number must be positive.");
        var store = await StoreScopeAsync(OrgId, storeId, false, ct);
        var match = await Repository.FindAsync<CheckoutDraft>(x => x.OrganizationId == OrgId && x.StoreId == storeId && x.ReceiptNumber == receiptNumber && x.CompletedOn != null && x.DeletedOn == null, ct)
            ?? throw PosException.Missing();
        var sale = await Repository.FindDraftAsync(match.Id, ct) ?? throw PosException.Missing();
        var refunds = await RefundsWithLinesAsync(sale.Id, ct);
        if (refunds.Any(x => x.Kind == VoidKind)) throw PosException.Conflict("This sale was voided.");
        if (await Repository.AnyAsync<AlphaRefundRequest>(x => x.SaleId == sale.Id && x.Status == PendingRequest, ct))
            throw PosException.Conflict("This sale already has a refund request waiting for approval.");

        if (model.Lines == null || model.Lines.Length is < 1 or > MaximumCartLines || model.Lines.Any(x => x == null) || model.Lines.Select(x => x.LineId).Distinct().Count() != model.Lines.Length)
            throw PosException.Invalid("Request 1–100 distinct sale lines.");
        var refunded = RefundedQuantities(refunds);
        var lines = sale.Lines.ToDictionary(x => x.Id);
        var requested = model.Lines.Select(input =>
        {
            if (!lines.TryGetValue(input.LineId, out var line)) throw PosException.Invalid("A refund line does not belong to this sale.");
            var remaining = line.Quantity - refunded.GetValueOrDefault(line.Id);
            if (input.Quantity < 1 || input.Quantity > remaining) throw PosException.Invalid($"Refund quantity for {line.Name} must be 1–{remaining}.");
            return new RefundRequestLineView(line.Id, line.Name, line.Sku, input.Quantity);
        }).ToArray();
        if (model.Method is not (CashTender or ExternalCardTender)) throw PosException.Invalid("Refund method must be cash or card-external.");

        var record = new AlphaRefundRequest { OrganizationId = sale.OrganizationId, StoreId = store.Id, SaleId = sale.Id, SaleReceiptNumber = receiptNumber,
            RequestedById = ActorId, Currency = sale.Currency, Method = model.Method, Issue = RefundReason(model.Issue),
            LinesJson = JsonSerializer.Serialize(requested), Status = PendingRequest };
        Repository.Add(record);
        Audit("Alpha.RefundRequest.Created", record.Id, store.Id);
        var actor = await ActorAsync(ct);
        return MapRefundRequest(new(record, store.Name, DisplayNameOf(actor), null));
    }, ct);

    public async Task<ResponseMessage> RefundRequestsAsync(Guid organizationId, Guid? storeId, string? status, Pagination page, CancellationToken ct)
    {
        await OrganizationScopeAsync(organizationId, ct);
        if (status is not (null or PendingRequest or ApprovedRequest or RejectedRequest)) throw PosException.Invalid("Status must be pending, approved or rejected.");
        var store = storeId;
        Guid? requestedBy = null;
        if (request.Role == UserRole.Manager) store = await SelectedStoreAsync(ct);
        if (request.Role == UserRole.Cashier)
        {
            var actor = await ActorAsync(ct);
            if (actor.Locations.Count != 1) throw PosException.Forbidden();
            store = actor.Locations.Single().LocationId;
            requestedBy = ActorId;
        }
        if (store.HasValue) await StoreScopeAsync(organizationId, store.Value, false, ct);
        var records = await Repository.RefundRequestsAsync(organizationId, store, requestedBy, status, page, ct);
        return ResponseMessage.Ok(new DataListResponse<RefundRequestView>(records.Items.Select(MapRefundRequest).ToList(), records.TotalCount, records.CurrentPage, records.PageSize));
    }

    public Task<ResponseMessage> ApproveRefundRequestAsync(Guid id, RefundApprovalInput model, string key, CancellationToken ct) => MutateAsync("Alpha.RefundRequest.Approve", key, new { id, model }, async () =>
    {
        var record = await DecidableRequestAsync(id, model.ExpectedRevision, ct);
        var refunds = await RefundsWithLinesAsync(record.SaleId, ct);
        // Refunds are revalidated now: the sale may have been refunded or voided since the request was raised.
        var context = await RefundableSaleAsync(record.SaleId, refunds.Count, ct);
        var dispositions = (model.Lines ?? []).GroupBy(x => x.LineId).ToDictionary(x => x.Key, x => x.First().Disposition);
        var input = new RefundInput
        {
            ExpectedRevision = refunds.Count,
            Reason = record.Issue,
            Method = record.Method,
            Lines = RequestLines(record).Select(x => new RefundLineInput { LineId = x.LineId, Quantity = x.Quantity, Disposition = dispositions.GetValueOrDefault(x.LineId) }).ToArray()
        };
        var refund = await RecordRequestedRefundAsync(context, input, ct);
        Decide(record, ApprovedRequest, model.Note);
        record.RefundId = refund.Id;
        Audit("Alpha.RefundRequest.Approved", record.Id, record.StoreId);
        return await RefundRequestViewAsync(record, ct);
    }, ct);

    public Task<ResponseMessage> RejectRefundRequestAsync(Guid id, RefundRejectionInput model, string key, CancellationToken ct) => MutateAsync("Alpha.RefundRequest.Reject", key, new { id, model }, async () =>
    {
        var record = await DecidableRequestAsync(id, model.ExpectedRevision, ct);
        Decide(record, RejectedRequest, RefundReason(model.Note));
        Audit("Alpha.RefundRequest.Rejected", record.Id, record.StoreId);
        return await RefundRequestViewAsync(record, ct);
    }, ct);

    // Organization administrators and the selected-store manager decide; cashiers and PlatformAdmin never do.
    private async Task<AlphaRefundRequest> DecidableRequestAsync(Guid id, long expectedRevision, CancellationToken ct)
    {
        if (request.Role is not (UserRole.Owner or UserRole.Admin or UserRole.Manager)) throw PosException.Forbidden();
        var record = await Repository.FindAsync<AlphaRefundRequest>(x => x.Id == id && x.OrganizationId == OrgId, ct) ?? throw PosException.Missing();
        await StoreScopeAsync(record.OrganizationId, record.StoreId, true, ct);
        if (record.Status != PendingRequest) throw PosException.Conflict("This request has already been decided.");
        if (record.Revision != expectedRevision) throw PosException.Conflict("This request changed. Reload it before deciding.");
        return record;
    }

    private void Decide(AlphaRefundRequest record, string status, string? note)
    {
        var trimmed = note?.Trim();
        if (trimmed?.Length > 200) throw PosException.Invalid("Note must be at most 200 characters.");
        record.Status = status;
        record.DecisionNote = string.IsNullOrEmpty(trimmed) ? null : trimmed;
        record.DecidedById = ActorId;
        record.DecidedOn = DateTime.UtcNow;
        record.ModifiedOn = DateTime.UtcNow;
        record.Revision++;
    }

    private async Task<RefundRequestView> RefundRequestViewAsync(AlphaRefundRequest record, CancellationToken ct)
    {
        var store = await Repository.FindAsync<Location>(x => x.Id == record.StoreId, ct) ?? throw PosException.Missing();
        var requester = await uow.UserRepository.FindUserAsync(x => x.Id == record.RequestedById, ct, false);
        var actor = await ActorAsync(ct);
        return MapRefundRequest(new(record, store.Name, requester == null ? "" : DisplayNameOf(requester), DisplayNameOf(actor)));
    }

    private static string DisplayNameOf(User user) => user.DisplayName == "" ? user.UserName : user.DisplayName;

    private static RefundRequestLineView[] RequestLines(AlphaRefundRequest record) => JsonSerializer.Deserialize<RefundRequestLineView[]>(record.LinesJson) ?? [];

    private static RefundRequestView MapRefundRequest(RefundRequestRecord x) => new(x.Request.Id, x.Request.StoreId, x.StoreName, x.Request.SaleId, x.Request.SaleReceiptNumber,
        x.Request.RequestedById, x.RequestedByName, x.Request.Currency, x.Request.Method, x.Request.Issue, RequestLines(x.Request), x.Request.Status, x.Request.Revision,
        x.Request.CreatedOn, x.DecidedByName, x.Request.DecidedOn, x.Request.DecisionNote, x.Request.RefundId);
}
