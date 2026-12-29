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

    private static RefundRequestInput RequestFor(Guid lineId, int quantity = 1) =>
        new() { Lines = [new() { LineId = lineId, Quantity = quantity }], Issue = "Item arrived damaged", Method = AlphaService.CashTender };

    [Fact]
    public async Task CashierRequestRefundsNothingUntilAManagerApproves()
    {
        using var f = await Fixture.Create();
        var (receipt, lineId) = await SaleForRequestAsync(f);
        var created = Assert.IsType<RefundRequestView>((await f.Service.RequestRefundAsync(f.Store.Id, receipt, RequestFor(lineId), Key(), default)).data);
        Assert.Equal((AlphaService.PendingRequest, 1L), (created.Status, created.Revision));
        Assert.Empty(await f.Context.Set<AlphaRefund>().ToListAsync());
        await AssertStatus(409, () => f.Service.RequestRefundAsync(f.Store.Id, receipt, RequestFor(lineId), Key(), default));
        await AssertStatus(403, () => f.Service.ApproveRefundRequestAsync(created.Id, new() { ExpectedRevision = 1 }, Key(), default));

        var manager = await SelectedManagerAsync(f);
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
        var created = Assert.IsType<RefundRequestView>((await f.Service.RequestRefundAsync(f.Store.Id, receipt, RequestFor(lineId, 2), Key(), default)).data);
        var manager = await SelectedManagerAsync(f);
        await AssertStatus(409, () => manager.RejectRefundRequestAsync(created.Id, new() { ExpectedRevision = 9, Note = "No fault found" }, Key(), default));

        var direct = new UnifiedPOS.Application.DTOs.OperationsDTO.RefundInput { ExpectedRevision = 0, Lines = [new() { LineId = lineId, Quantity = 1 }], Reason = "Changed mind", Method = AlphaService.CashTender };
        // While approval is pending the cashier cannot refund the receipt themselves.
        await AssertStatus(409, () => f.Service.RefundReceiptSaleAsync(f.Store.Id, receipt, direct, Key(), default));
        // The manager refunds one unit on the sale, so approving two is no longer possible.
        var saleId = (await f.Context.Set<CheckoutDraft>().SingleAsync()).Id;
        await manager.RefundSaleAsync(saleId, direct, Key(), default);
        await AssertStatus(400, () => manager.ApproveRefundRequestAsync(created.Id, new() { ExpectedRevision = 1 }, Key(), default));

        var rejected = Assert.IsType<RefundRequestView>((await manager.RejectRefundRequestAsync(created.Id, new() { ExpectedRevision = 1, Note = "Already refunded" }, Key(), default)).data);
        Assert.Equal((AlphaService.RejectedRequest, "Already refunded"), (rejected.Status, rejected.DecisionNote));
        Assert.Single(await f.Context.Set<AlphaRefund>().ToListAsync());
    }

    [Fact]
    public async Task OnlyCashiersRaiseRequestsAndPlatformCannotDecide()
    {
        using var f = await Fixture.Create();
        var (receipt, lineId) = await SaleForRequestAsync(f);
        var manager = await SelectedManagerAsync(f);
        await AssertStatus(403, () => manager.RequestRefundAsync(f.Store.Id, receipt, RequestFor(lineId), Key(), default));
        await AssertStatus(400, () => f.Service.RequestRefundAsync(f.Store.Id, receipt, RequestFor(lineId, 3), Key(), default));
        var created = Assert.IsType<RefundRequestView>((await f.Service.RequestRefundAsync(f.Store.Id, receipt, RequestFor(lineId), Key(), default)).data);
        var platform = await f.AddActor(UserRole.PlatformAdmin, true);
        await AssertStatus(403, () => f.For(platform.User, platform.Session).RejectRefundRequestAsync(created.Id, new() { ExpectedRevision = 1, Note = "Not allowed" }, Key(), default));
    }
}
