using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Services;
using UnifiedPOS.Domain.Entities;
using Xunit;
using static UnifiedPOS.Application.DTOs.OperationsDTO;
using static UnifiedPOS.Application.DTOs.ReturnDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    private static VoucherInput VoucherFor(Guid lineId, int quantity = 1, string kind = AlphaService.RefundVoucher, bool exception = false) =>
        new() { Kind = kind, Lines = [new() { LineId = lineId, Quantity = quantity }], Reason = "Item was torn", Exception = exception };

    private static VoucherRedeemInput Received(Guid lineId) => new() { Lines = [new() { LineId = lineId, Disposition = "discard" }] };

    [Fact]
    public async Task NothingIsRefundedUntilTheCashierReceivesTheItems()
    {
        using var f = await Fixture.Create();
        var (receipt, lineId) = await SaleForRequestAsync(f);
        var manager = await SelectedManagerAsync(f);
        await AssertStatus(403, () => f.Service.IssueVoucherAsync(f.Store.Id, receipt, VoucherFor(lineId), Key(), default));

        var voucher = Assert.IsType<VoucherView>((await manager.IssueVoucherAsync(f.Store.Id, receipt, VoucherFor(lineId), Key(), default)).data);
        Assert.Equal((AlphaService.OpenStatus, 125L, 8), (voucher.Status, voucher.AmountCents, voucher.Code.Length));
        Assert.Empty(await f.Context.Set<AlphaRefund>().ToListAsync());
        await AssertStatus(409, () => manager.IssueVoucherAsync(f.Store.Id, receipt, VoucherFor(lineId), Key(), default));
        await AssertStatus(403, () => manager.RedeemVoucherAsync(f.Store.Id, voucher.Code, Received(lineId), Key(), default));

        var found = Assert.IsType<VoucherView>((await f.Service.VoucherByCodeAsync(f.Store.Id, voucher.Code, default)).data);
        Assert.Equal(voucher.Id, found.Id);
        var key = Key();
        var done = Assert.IsType<VoucherRedemptionView>((await f.Service.RedeemVoucherAsync(f.Store.Id, voucher.Code, Received(lineId), key, default)).data);
        await f.Service.RedeemVoucherAsync(f.Store.Id, voucher.Code, Received(lineId), key, default);
        Assert.Equal((AlphaService.RedeemedStatus, 125L), (done.Voucher.Status, done.Refund.AmountCents));
        Assert.Single(await f.Context.Set<AlphaRefund>().ToListAsync());
        await AssertStatus(409, () => f.Service.RedeemVoucherAsync(f.Store.Id, voucher.Code, Received(lineId), Key(), default));
    }

    [Fact]
    public async Task LateOrBarredReturnsNeedAnException()
    {
        using var f = await Fixture.Create();
        // The rule that counts is the one the product had when it was sold.
        (await f.Context.Set<Product>().SingleAsync(x => x.Id == f.Product.Id)).NotRefundable = true;
        await f.Context.SaveChangesAsync();
        var (receipt, lineId) = await SaleForRequestAsync(f);
        (await f.Context.Set<Product>().SingleAsync(x => x.Id == f.Product.Id)).NotRefundable = false;
        await f.Context.SaveChangesAsync();
        var manager = await SelectedManagerAsync(f);

        await AssertStatus(409, () => manager.IssueVoucherAsync(f.Store.Id, receipt, VoucherFor(lineId), Key(), default));
        var exchange = Assert.IsType<VoucherView>((await manager.IssueVoucherAsync(f.Store.Id, receipt, VoucherFor(lineId, kind: AlphaService.ExchangeVoucher), Key(), default)).data);
        await manager.CancelVoucherAsync(exchange.Id, Key(), default);

        var sale = await f.Context.Set<CheckoutDraft>().SingleAsync();
        sale.CompletedOn = DateTime.UtcNow.AddDays(-30);
        // Completed sales are immutable through the service; only the test moves one into the past.
        f.Context.SaveChanges();
        await AssertStatus(409, () => manager.IssueVoucherAsync(f.Store.Id, receipt, VoucherFor(lineId, kind: AlphaService.ExchangeVoucher), Key(), default));
        var allowed = Assert.IsType<VoucherView>((await manager.IssueVoucherAsync(f.Store.Id, receipt, VoucherFor(lineId, exception: true), Key(), default)).data);
        Assert.True(allowed.Exception);
        // An open voucher holds the items against a second, immediate refund.
        var direct = new RefundInput { ExpectedRevision = 0, Lines = [new() { LineId = lineId, Quantity = 1 }], Reason = "Changed mind", Method = AlphaService.CashTender };
        await AssertStatus(409, () => manager.RefundSaleAsync(sale.Id, direct, Key(), default));
    }

    [Fact]
    public async Task ReturnDaysAreSetByAdministratorsOnly()
    {
        using var f = await Fixture.Create();
        var manager = await SelectedManagerAsync(f);
        var organization = f.Actor.OrganizationId;
        var policy = Assert.IsType<ReturnPolicyView>((await manager.ReturnPolicyAsync(organization, default)).data);
        Assert.Equal((10, 10, 7), (policy.RefundDays, policy.ExchangeDays, policy.VoucherDays));
        await AssertStatus(403, () => manager.SaveReturnPolicyAsync(organization, new() { RefundDays = 30, ExchangeDays = 30, VoucherDays = 7 }, Key(), default));
    }

    private static async Task<(long Receipt, Guid LineId)> SaleForRequestAsync(Fixture f)
    {
        var sale = await CompleteCashSaleAsync(f);
        return (sale.ReceiptNumber!.Value, (await f.Context.Set<CheckoutDraftLine>().SingleAsync()).Id);
    }
}
