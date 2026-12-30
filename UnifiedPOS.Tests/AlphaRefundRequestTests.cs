using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Services;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using Xunit;
using static UnifiedPOS.Application.DTOs.RefundRequestDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    private static async Task<(long Receipt, Guid LineId)> SaleForRequestAsync(Fixture f)
    {
        var sale = await CompleteCashSaleAsync(f);
        return (sale.ReceiptNumber!.Value, (await f.Context.Set<CheckoutDraftLine>().SingleAsync()).Id);
    }

    // Requests can no longer be raised; those already waiting are still decided.
    private static async Task<AlphaRefundRequest> PendingRequestAsync(Fixture f, long receipt, Guid lineId, int quantity = 1)
    {
        var sale = await f.Context.Set<CheckoutDraft>().SingleAsync();
        var line = await f.Context.Set<CheckoutDraftLine>().SingleAsync(x => x.Id == lineId);
        var record = new AlphaRefundRequest
        {
            OrganizationId = sale.OrganizationId, StoreId = sale.StoreId, SaleId = sale.Id, SaleReceiptNumber = receipt,
            RequestedById = sale.CashierId, Currency = sale.Currency, Method = AlphaService.CashTender, Issue = "Item arrived damaged",
            Status = AlphaService.PendingRequest,
            LinesJson = System.Text.Json.JsonSerializer.Serialize(new[] { new RefundRequestLineView(line.Id, line.Name, line.Sku, quantity) })
        };
        f.Context.Add(record);
        await f.Context.SaveChangesAsync();
        return record;
    }

    [Fact]
    public async Task APendingRequestRefundsNothingUntilAManagerApproves()
    {
        using var f = await Fixture.Create();
        var (receipt, lineId) = await SaleForRequestAsync(f);
        var created = await PendingRequestAsync(f, receipt, lineId);
        Assert.Empty(await f.Context.Set<AlphaRefund>().ToListAsync());
        await AssertStatus(403, () => f.Service.ApproveRefundRequestAsync(created.Id, new() { ExpectedRevision = 1 }, Key(), default));

        var manager = await SelectedManagerAsync(f);
        await AssertStatus(409, () => manager.IssueVoucherAsync(f.Store.Id, receipt, VoucherFor(lineId), Key(), default));
        var key = Key();
        var approval = new RefundApprovalInput { ExpectedRevision = 1, Lines = [new() { LineId = lineId, Disposition = "discard" }] };
        var approved = Assert.IsType<RefundRequestView>((await manager.ApproveRefundRequestAsync(created.Id, approval, key, default)).data);
        await manager.ApproveRefundRequestAsync(created.Id, approval, key, default);
        var refund = Assert.Single(await f.Context.Set<AlphaRefund>().ToListAsync());
        Assert.Equal((AlphaService.ApprovedRequest, refund.Id, 125L), (approved.Status, approved.RefundId, refund.AmountCents));
        await AssertStatus(409, () => manager.ApproveRefundRequestAsync(created.Id, approval, Key(), default));
    }

    [Fact]
    public async Task RejectedRequestsRecordNoRefundAndStaleApprovalsAreRefused()
    {
        using var f = await Fixture.Create();
        var (receipt, lineId) = await SaleForRequestAsync(f);
        var created = await PendingRequestAsync(f, receipt, lineId, 2);
        var manager = await SelectedManagerAsync(f);
        await AssertStatus(409, () => manager.RejectRefundRequestAsync(created.Id, new() { ExpectedRevision = 9, Note = "No fault found" }, Key(), default));

        var direct = new UnifiedPOS.Application.DTOs.OperationsDTO.RefundInput { ExpectedRevision = 0, Lines = [new() { LineId = lineId, Quantity = 1 }], Reason = "Changed mind", Method = AlphaService.CashTender };
        // The manager refunds one unit on the sale, so approving two is no longer possible.
        var saleId = (await f.Context.Set<CheckoutDraft>().SingleAsync()).Id;
        await manager.RefundSaleAsync(saleId, direct, Key(), default);
        await AssertStatus(400, () => manager.ApproveRefundRequestAsync(created.Id, new() { ExpectedRevision = 1 }, Key(), default));

        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        await AssertStatus(403, () => f.For(platform.User, platform.Session).RejectRefundRequestAsync(created.Id, new() { ExpectedRevision = 1, Note = "Not allowed" }, Key(), default));
        var rejected = Assert.IsType<RefundRequestView>((await manager.RejectRefundRequestAsync(created.Id, new() { ExpectedRevision = 1, Note = "Already refunded" }, Key(), default)).data);
        Assert.Equal((AlphaService.RejectedRequest, "Already refunded"), (rejected.Status, rejected.DecisionNote));
        Assert.Single(await f.Context.Set<AlphaRefund>().ToListAsync());
    }
}
