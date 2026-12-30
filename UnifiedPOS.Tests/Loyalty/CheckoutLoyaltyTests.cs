using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using UnifiedPOS.API.Loyalty;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.LoyaltyProgram.Services;
using UnifiedPOS.Application.Services;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.OperationsDTO;
using static UnifiedPOS.Application.DTOs.ReturnDTO;

namespace UnifiedPOS.Tests.Loyalty;

/// <summary>Loyalty points at the POS checkout: the bill is reduced and the sale and points save together.</summary>
public class CheckoutLoyaltyTests
{
    private const long Price = 10_000;

    private sealed record Till(LoyaltyHarness H, AlphaService Pos, AlphaService Owner, Location Store, Register Register, Product Product, Guid MemberId) : IDisposable
    {
        public DraftInput Cart(int redeem = 0, int quantity = 1) => new()
        {
            RegisterId = Register.Id, Currency = "USD", CustomerId = MemberId, RedeemPoints = redeem,
            Lines = [new() { ProductId = Product.Id, Quantity = quantity }],
        };

        /// <summary>Quotes, saves and completes one sale, paying the total in cash.</summary>
        public async Task<DraftView> SellAsync(int redeem = 0, int quantity = 1)
        {
            var id = Guid.NewGuid();
            var quote = Assert.IsType<QuoteView>((await Pos.QuoteDraftAsync(id, Cart(redeem, quantity), Key(), default)).data);
            var cart = Cart(redeem, quantity);
            cart.QuoteId = quote.QuoteId;
            cart.PlannedCashCents = quote.TotalCents;
            await Pos.SaveDraftAsync(id, cart, Key(), default);
            return Assert.IsType<DraftView>((await Pos.CompleteDraftAsync(id, await H.Context.Paid(id, 1), Key(), default)).data);
        }

        /// <summary>An owner issues a voucher for part of a receipt and the cashier redeems it.</summary>
        public async Task<RefundView> RefundAsync(DraftView sale, int quantity)
        {
            H.Context.ChangeTracker.Clear();
            var found = Assert.IsType<SaleRefundsView>((await Owner.RefundableReceiptAsync(Store.Id, sale.ReceiptNumber!.Value, default)).data);
            var lineId = found.Lines[0].LineId;
            var voucher = Assert.IsType<VoucherView>((await Owner.IssueVoucherAsync(Store.Id, sale.ReceiptNumber!.Value,
                new() { Kind = "refund", Reason = "Changed mind", Lines = [new() { LineId = lineId, Quantity = quantity }] }, Key(), default)).data);
            var done = Assert.IsType<VoucherRedemptionView>((await Pos.RedeemVoucherAsync(Store.Id, voucher.Code,
                new() { Lines = [new() { LineId = lineId, Disposition = "restock" }] }, Key(), default)).data);
            return done.Refund;
        }

        /// <summary>Rings up the replacement items for a refund.</summary>
        public async Task<DraftView> ExchangeAsync(Guid refundId)
        {
            var id = Guid.NewGuid();
            var quote = Assert.IsType<QuoteView>((await Pos.QuoteDraftAsync(id, Cart(), Key(), default)).data);
            var cart = Cart();
            cart.QuoteId = quote.QuoteId; cart.PlannedCashCents = quote.TotalCents; cart.ExchangeRefundId = refundId;
            await Pos.SaveDraftAsync(id, cart, Key(), default);
            return Assert.IsType<DraftView>((await Pos.CompleteDraftAsync(id, await H.Context.Paid(id, 1), Key(), default)).data);
        }

        /// <summary>Like <see cref="RefundAsync"/>, but the value is put towards new items.</summary>
        public async Task<VoucherRedemptionView> ExchangeVoucherAsync(DraftView sale, int quantity)
        {
            H.Context.ChangeTracker.Clear();
            var found = Assert.IsType<SaleRefundsView>((await Owner.RefundableReceiptAsync(Store.Id, sale.ReceiptNumber!.Value, default)).data);
            var lineId = found.Lines[0].LineId;
            var voucher = Assert.IsType<VoucherView>((await Owner.IssueVoucherAsync(Store.Id, sale.ReceiptNumber!.Value,
                new() { Kind = "exchange", Reason = "Wrong size", Lines = [new() { LineId = lineId, Quantity = quantity }] }, Key(), default)).data);
            return Assert.IsType<VoucherRedemptionView>((await Pos.RedeemVoucherAsync(Store.Id, voucher.Code,
                new() { Lines = [new() { LineId = lineId, Disposition = "restock" }] }, Key(), default)).data);
        }

        /// <summary>Saves a one-item replacement sale, as the register does before payment.</summary>
        public async Task<DraftView> HoldExchangeAsync(Guid refundId, Guid id, int quantity)
        {
            var quote = Assert.IsType<QuoteView>((await Pos.QuoteDraftAsync(id, Cart(quantity: quantity), Key(), default)).data);
            var cart = Cart(quantity: quantity);
            cart.QuoteId = quote.QuoteId; cart.PlannedCashCents = quote.TotalCents; cart.ExchangeRefundId = refundId;
            return Assert.IsType<DraftView>((await Pos.SaveDraftAsync(id, cart, Key(), default)).data);
        }

        public Task<int> BalanceAsync() => H.Context.Set<LedgerEntry>().Where(x => x.CustomerId == MemberId).SumAsync(x => x.Points);
        public void Dispose() => H.Dispose();
    }

    private static string Key() => Guid.NewGuid().ToString("N");

    private static async Task<Till> OpenAsync()
    {
        var h = new LoyaltyHarness();
        var store = await h.AddStoreAsync();
        var cashier = await h.AddStaffAsync(UserRole.Cashier);
        var member = await h.AddMemberAsync();
        var register = new Register { Name = "Till", LocationId = store.Id, IsActive = true };
        var category = new Category { Name = "General", OrganizationId = h.Organization.Id };
        var product = new Product { Name = "Kettle", Sku = "KETTLE", PriceCents = Price, Currency = "USD", OrganizationId = h.Organization.Id, CategoryId = category.Id, SubmittedAtLocationId = store.Id };
        h.Context.Add(new StoreStock { LocationId = store.Id, ProductId = product.Id, Quantity = 1000 });
        var session = new Session { UserId = cashier.Id, RefreshTokenHash = Key(), ExpiresOn = DateTime.UtcNow.AddHours(1) };
        h.Context.AddRange(register, category, product, session, new UserRegister { UserId = cashier.Id, RegisterId = register.Id },
            new CashShift { OrganizationId = h.Organization.Id, StoreId = store.Id, RegisterId = register.Id, Currency = "USD", OpenedBy = cashier.Id, OpenedByName = "cashier" });
        if (!await h.Context.Set<UserLocation>().AnyAsync(x => x.UserId == cashier.Id))
            h.Context.Add(new UserLocation { UserId = cashier.Id, LocationId = store.Id });
        await h.Context.SaveChangesAsync();
        var actor = new TestRequestContext(cashier.Id, h.Organization.Id, UserRole.Cashier, session.Id);
        var loyalty = new LoyaltyRegisterService(h.UnitOfWork, actor, new LoyaltyLedgerService(h.UnitOfWork, h.Clock),
            new LoyaltySettingsService(h.UnitOfWork), h.Notifications, h.Clock, NullLogger<LoyaltyRegisterService>.Instance);
        var owner = await h.AddStaffAsync(UserRole.Owner);
        var ownerSession = new Session { UserId = owner.Id, RefreshTokenHash = Key(), ExpiresOn = DateTime.UtcNow.AddHours(1) };
        h.Context.Add(ownerSession);
        await h.Context.SaveChangesAsync();
        var issuer = new AlphaService(h.UnitOfWork, new TestRequestContext(owner.Id, h.Organization.Id, UserRole.Owner, ownerSession.Id), new PasswordHasher<User>(), loyalty);
        return new Till(h, new AlphaService(h.UnitOfWork, actor, new PasswordHasher<User>(), loyalty), issuer, store, register, product, member.CustomerId);
    }

    [Fact]
    public async Task Exchange_credit_stays_with_a_held_sale_and_only_the_difference_is_paid()
    {
        using var till = await OpenAsync();
        var sale = await till.SellAsync();
        var done = await till.ExchangeVoucherAsync(sale, 1);
        Assert.Equal((AlphaService.ExchangeCreditTender, false), (done.Refund.Method, done.Voucher.CreditUsed));
        var id = Guid.NewGuid();

        var held = await till.HoldExchangeAsync(done.Refund.Id, id, quantity: 2);
        Assert.Equal((done.Refund.AmountCents, sale.ReceiptNumber), (held.ExchangeCreditCents, held.ExchangeReceiptNumber));

        var due = held.TotalCents - held.ExchangeCreditCents;
        var completed = Assert.IsType<DraftView>((await till.Pos.CompleteDraftAsync(id,
            new() { ExpectedRevision = held.Revision, Tenders = [new() { Method = AlphaService.CashTender, AmountCents = due }] }, Key(), default)).data);

        Assert.Equal([(AlphaService.ExchangeCreditTender, held.ExchangeCreditCents), (AlphaService.CashTender, due)],
            completed.Tenders!.Select(x => (x.Method, x.AmountCents)));
        Assert.Equal((completed.TotalCents, 0L), (completed.PlannedCashCents, completed.ChangeDueCents));
    }

    [Fact]
    public async Task Completing_a_members_sale_earns_points_without_a_second_call()
    {
        using var till = await OpenAsync();

        var sale = await till.SellAsync();

        Assert.Equal(100, sale.PointsEarned);
        Assert.Equal(100, await till.BalanceAsync());
    }

    [Fact]
    public async Task Redeemed_points_come_off_the_bill_and_only_money_earns()
    {
        using var till = await OpenAsync();
        await till.SellAsync();

        var sale = await till.SellAsync(redeem: 100);

        Assert.Equal(Price - 100, sale.TotalCents);
        Assert.Equal(100, sale.PointsRedeemed);
        Assert.Equal(99, sale.PointsEarned);
        Assert.Equal("points", Assert.Single(sale.Discounts!).Source);
        Assert.Equal(99, await till.BalanceAsync());
    }

    [Fact]
    public async Task More_points_than_the_member_has_are_refused()
    {
        using var till = await OpenAsync();
        await till.SellAsync();

        var error = await Assert.ThrowsAsync<DomainError>(() => till.Pos.QuoteDraftAsync(Guid.NewGuid(), till.Cart(redeem: 500), Key(), default));

        Assert.Equal(ErrorCodes.InsufficientPoints, error.Code);
    }

    [Fact]
    public async Task Partial_refunds_take_back_earned_points_in_proportion()
    {
        using var till = await OpenAsync();
        var sale = await till.SellAsync(quantity: 2);

        var first = await till.RefundAsync(sale, 1);
        var second = await till.RefundAsync(sale, 1);

        Assert.Equal(100, first.PointsReversed);
        Assert.Equal(100, second.PointsReversed);
        Assert.Equal(0, await till.BalanceAsync());
    }

    [Fact]
    public async Task A_refund_gives_back_the_points_that_were_used()
    {
        using var till = await OpenAsync();
        await till.SellAsync();
        var sale = await till.SellAsync(redeem: 100);

        var refund = await till.RefundAsync(sale, 1);

        Assert.Equal(Price - 100, refund.AmountCents);
        Assert.Equal(100, refund.PointsRestored);
        Assert.Equal(99, refund.PointsReversed);
        Assert.Equal(100, await till.BalanceAsync());
    }

    [Fact]
    public async Task An_exchange_links_the_refund_to_the_replacement_sale_once()
    {
        using var till = await OpenAsync();
        var sale = await till.SellAsync();
        var refund = await till.RefundAsync(sale, 1);

        var replacement = await till.ExchangeAsync(refund.Id);
        var again = await Assert.ThrowsAsync<PosException>(() => till.ExchangeAsync(refund.Id));

        Assert.Equal(refund.Id, replacement.ExchangeRefundId);
        Assert.Equal(409, again.StatusCode);
    }
}
