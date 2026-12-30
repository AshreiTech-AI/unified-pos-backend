using System.Security.Cryptography;
using System.Text.Json;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.ReturnDTO;

namespace UnifiedPOS.Application.Services;

// Returns in two steps: an administrator or manager issues a voucher against a receipt, then a cashier receives
// the items and redeems it. Only redemption records the refund, moves stock and adjusts loyalty points.
public sealed partial class AlphaService
{
    public const string RefundVoucher = "refund";
    public const string ExchangeVoucher = "exchange";
    public const string OpenStatus = "open";
    public const string RedeemedStatus = "redeemed";
    public const string CancelledStatus = "cancelled";
    public const string ExpiredStatus = "expired";

    public async Task<ResponseMessage> ReturnPolicyAsync(Guid organizationId, CancellationToken ct)
    {
        await OrganizationScopeAsync(organizationId, ct);
        var organization = await Repository.FindAsync<Organization>(x => x.Id == organizationId, ct) ?? throw PosException.Missing();
        return ResponseMessage.Ok(MapPolicy(organization));
    }

    public Task<ResponseMessage> SaveReturnPolicyAsync(Guid organizationId, ReturnPolicyInput model, string key, CancellationToken ct) => MutateAsync("Alpha.ReturnPolicy.Save", key, new { organizationId, model }, async () =>
    {
        if (!OrganizationAdmin && !Platform) throw PosException.Forbidden();
        await OrganizationScopeAsync(organizationId, ct);
        if (model.RefundDays is < 0 or > 365 || model.ExchangeDays is < 0 or > 365 || model.VoucherDays is < 1 or > 365)
            throw PosException.Invalid("Return days must be 0–365 and voucher days 1–365.");
        var organization = await Repository.FindAsync<Organization>(x => x.Id == organizationId, ct) ?? throw PosException.Missing();
        organization.RefundWindowDays = model.RefundDays;
        organization.ExchangeWindowDays = model.ExchangeDays;
        organization.VoucherValidDays = model.VoucherDays;
        organization.ModifiedOn = DateTime.UtcNow;
        AuditOrganization(organizationId, "Alpha.ReturnPolicy.Changed", organizationId, null);
        return MapPolicy(organization);
    }, ct);

    public Task<ResponseMessage> IssueVoucherAsync(Guid storeId, long receiptNumber, VoucherInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Voucher.Issue", key, new { storeId, receiptNumber, model }, async () =>
    {
        var store = await ReturnStoreAsync(storeId, ct);
        var sale = await ReceiptSaleAsync(storeId, receiptNumber, ct);
        var refunds = await RefundsWithLinesAsync(sale.Id, ct);
        if (refunds.Any(x => x.Kind == VoidKind)) throw PosException.Conflict("This sale was voided.");
        if (await AwaitingApprovalAsync(sale.Id, ct)) throw PosException.Conflict("Decide this sale's pending refund request first.");
        var now = DateTime.UtcNow;
        foreach (var old in await Repository.TrackedListAsync<AlphaReturnVoucher>(x => x.SaleId == sale.Id && x.Status == OpenStatus, ct))
        {
            if (old.ExpiresOn > now) throw PosException.Conflict($"Voucher {old.Code} is already open for this sale.");
            Close(old, ExpiredStatus);
            await uow.SaveChangesAsync(ct);
        }
        if (model.Kind is not (RefundVoucher or ExchangeVoucher)) throw PosException.Invalid("Choose a refund or an exchange.");
        var reason = RefundReason(model.Reason);
        if (model.Lines == null || model.Lines.Length is < 1 or > MaximumCartLines || model.Lines.Any(x => x == null) || model.Lines.Select(x => x.LineId).Distinct().Count() != model.Lines.Length)
            throw PosException.Invalid("Return 1–100 distinct sale lines.");

        var organization = await Repository.FindAsync<Organization>(x => x.Id == sale.OrganizationId, ct) ?? throw PosException.Missing();
        var zone = StoreTimeZone(store);
        var today = LocalDate(now, zone);
        var refunded = RefundedQuantities(refunds);
        var lines = sale.Lines.ToDictionary(x => x.Id);
        var requested = model.Lines.Select(input =>
        {
            if (!lines.TryGetValue(input.LineId, out var line)) throw PosException.Invalid("A returned line does not belong to this sale.");
            var remaining = line.Quantity - refunded.GetValueOrDefault(line.Id);
            if (input.Quantity < 1 || input.Quantity > remaining) throw PosException.Invalid($"Return quantity for {line.Name} must be 1–{remaining}.");
            return (Line: line, input.Quantity);
        }).ToList();
        if (!model.Exception)
        {
            var days = model.Kind == RefundVoucher ? organization.RefundWindowDays : organization.ExchangeWindowDays;
            if (today > LocalDate(sale.CompletedOn!.Value, zone).AddDays(days))
                throw PosException.Conflict($"The {days}-day {model.Kind} period for this sale has passed. It needs an exception.");
            var barred = requested.Where(x => model.Kind == RefundVoucher ? x.Line.NotRefundable : x.Line.NotExchangeable).Select(x => x.Line.Name).ToArray();
            if (barred.Length > 0)
                throw PosException.Conflict($"Not {(model.Kind == RefundVoucher ? "refundable" : "exchangeable")}: {string.Join(", ", barred)}. It needs an exception.");
        }

        var gross = sale.Lines.Sum(x => x.UnitPriceCents * x.Quantity);
        var part = requested.Sum(x => x.Line.UnitPriceCents * x.Quantity);
        var completesSale = sale.Lines.All(line => refunded.GetValueOrDefault(line.Id) + requested.Where(x => x.Line.Id == line.Id).Sum(x => x.Quantity) == line.Quantity);
        var amount = completesSale ? sale.TotalCents - refunds.Sum(x => x.AmountCents) : Proportion(sale.TotalCents, part, gross);
        if (amount < 0 || (amount == 0 && sale.PointsRedeemed == 0)) throw PosException.Conflict("Nothing remains to return on these lines.");

        string code;
        do code = RandomNumberGenerator.GetInt32(10_000_000, 100_000_000).ToString();
        while (await Repository.AnyAsync<AlphaReturnVoucher>(x => x.OrganizationId == sale.OrganizationId && x.Code == code, ct));
        var voucher = new AlphaReturnVoucher
        {
            OrganizationId = sale.OrganizationId, StoreId = store.Id, SaleId = sale.Id, SaleReceiptNumber = receiptNumber, Code = code,
            Kind = model.Kind, Currency = sale.Currency, AmountCents = amount, Reason = reason, IsException = model.Exception, Status = OpenStatus,
            ExpiresOn = LocalMidnightUtc(today.AddDays(organization.VoucherValidDays + 1), zone), IssuedById = ActorId,
            LinesJson = JsonSerializer.Serialize(requested.Select(x => new VoucherLineView(x.Line.Id, x.Line.Name, x.Line.Sku, x.Quantity)))
        };
        Repository.Add(voucher);
        Audit(model.Exception ? "Alpha.Voucher.IssuedException" : "Alpha.Voucher.Issued", voucher.Id, store.Id);
        return await VoucherViewAsync(voucher, ct);
    }, ct);

    public async Task<ResponseMessage> VouchersAsync(Guid organizationId, Guid? storeId, Pagination page, CancellationToken ct)
    {
        await OrganizationScopeAsync(organizationId, ct);
        if (request.Role == UserRole.Cashier) throw PosException.Forbidden();
        var store = request.Role == UserRole.Manager ? await SelectedStoreAsync(ct) : storeId;
        if (store.HasValue) await StoreScopeAsync(organizationId, store.Value, false, ct);
        var records = await Repository.ReturnVouchersAsync(organizationId, store, page, ct);
        var views = new List<VoucherView>();
        foreach (var record in records.Items) views.Add(await VoucherViewAsync(record, ct));
        return ResponseMessage.Ok(new DataListResponse<VoucherView>(views, records.TotalCount, records.CurrentPage, records.PageSize));
    }

    public Task<ResponseMessage> CancelVoucherAsync(Guid id, string key, CancellationToken ct) => MutateAsync("Alpha.Voucher.Cancel", key, new { id }, async () =>
    {
        var voucher = await Repository.FindAsync<AlphaReturnVoucher>(x => x.Id == id && (Platform || x.OrganizationId == OrgId), ct) ?? throw PosException.Missing();
        await ReturnStoreAsync(voucher.StoreId, ct);
        if (voucher.Status != OpenStatus) throw PosException.Conflict("Only an open voucher can be cancelled.");
        Close(voucher, CancelledStatus);
        Audit("Alpha.Voucher.Cancelled", voucher.Id, voucher.StoreId);
        return await VoucherViewAsync(voucher, ct);
    }, ct);

    public async Task<ResponseMessage> VoucherByCodeAsync(Guid storeId, string code, CancellationToken ct)
    {
        if (request.Role != UserRole.Cashier) throw PosException.Forbidden();
        await StoreScopeAsync(OrgId, storeId, false, ct);
        var voucher = await Repository.FindAsync<AlphaReturnVoucher>(x => x.OrganizationId == OrgId && x.StoreId == storeId && x.Code == code, ct)
            ?? throw PosException.Missing();
        return ResponseMessage.Ok(await VoucherViewAsync(voucher, ct));
    }

    public Task<ResponseMessage> RedeemVoucherAsync(Guid storeId, string code, VoucherRedeemInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Voucher.Redeem", key, new { storeId, code, model }, async () =>
    {
        if (request.Role != UserRole.Cashier) throw PosException.Forbidden();
        var store = await StoreScopeAsync(OrgId, storeId, false, ct);
        var voucher = await Repository.FindAsync<AlphaReturnVoucher>(x => x.OrganizationId == OrgId && x.StoreId == storeId && x.Code == code, ct)
            ?? throw PosException.Missing();
        if (voucher.Status == RedeemedStatus) throw PosException.Conflict("This voucher has already been used.");
        if (voucher.Status != OpenStatus || voucher.ExpiresOn <= DateTime.UtcNow) throw PosException.Conflict("This voucher is no longer valid.");
        var sale = await Repository.FindDraftAsync(voucher.SaleId, ct) ?? throw PosException.Missing();
        var refunds = await RefundsWithLinesAsync(sale.Id, ct);
        if (refunds.Any(x => x.Kind == VoidKind)) throw PosException.Conflict("This sale was voided.");
        var refunded = RefundedQuantities(refunds);
        var lines = sale.Lines.ToDictionary(x => x.Id);
        var requested = VoucherLines(voucher).Select(x =>
        {
            if (!lines.TryGetValue(x.LineId, out var line) || x.Quantity > line.Quantity - refunded.GetValueOrDefault(x.LineId))
                throw PosException.Conflict("The sale changed since this voucher was issued. Ask for a new voucher.");
            return (Line: line, x.Quantity);
        }).ToList();
        var dispositions = (model.Lines ?? []).Where(x => x != null).GroupBy(x => x.LineId).ToDictionary(x => x.Key, x => x.First().Disposition);
        var refund = await RecordRefundAsync(new(sale, store, refunds, refunded), RefundKind, requested, voucher.Reason, CashTender, dispositions, ct);
        Close(voucher, RedeemedStatus);
        voucher.RedeemedById = ActorId;
        voucher.RedeemedOn = DateTime.UtcNow;
        voucher.RefundId = refund.Id;
        Audit("Alpha.Voucher.Redeemed", voucher.Id, store.Id);
        return new VoucherRedemptionView(await VoucherViewAsync(voucher, ct), refund);
    }, ct);

    // Owner/Admin in their organization, the selected-store manager, and PlatformAdmin issue and cancel.
    private async Task<Location> ReturnStoreAsync(Guid storeId, CancellationToken ct)
    {
        if (request.Role is not (UserRole.Owner or UserRole.Admin or UserRole.Manager)) throw PosException.Forbidden();
        var store = await StoreScopeAsync(OrgId, storeId, false, ct);
        if (request.Role == UserRole.Manager && await SelectedStoreAsync(ct) != storeId) throw PosException.Forbidden();
        return store;
    }

    private async Task<CheckoutDraft> ReceiptSaleAsync(Guid storeId, long receiptNumber, CancellationToken ct)
    {
        if (receiptNumber <= 0) throw PosException.Invalid("Receipt number must be positive.");
        var match = await Repository.FindAsync<CheckoutDraft>(x => x.OrganizationId == OrgId && x.StoreId == storeId && x.ReceiptNumber == receiptNumber && x.CompletedOn != null && x.DeletedOn == null, ct)
            ?? throw PosException.Missing();
        return await Repository.FindDraftAsync(match.Id, ct) ?? throw PosException.Missing();
    }

    private async Task<AlphaReturnVoucher?> OpenVoucherAsync(Guid saleId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        return await Repository.FindAsync<AlphaReturnVoucher>(x => x.SaleId == saleId && x.Status == OpenStatus && x.ExpiresOn > now, ct);
    }

    private static void Close(AlphaReturnVoucher voucher, string status)
    {
        voucher.Status = status;
        voucher.Revision++;
        voucher.ModifiedOn = DateTime.UtcNow;
    }

    private async Task<VoucherView> VoucherViewAsync(AlphaReturnVoucher x, CancellationToken ct)
    {
        var store = await Repository.FindAsync<Location>(s => s.Id == x.StoreId, ct) ?? throw PosException.Missing();
        async Task<string?> NameAsync(Guid? id) =>
            id is Guid user && await uow.UserRepository.FindUserAsync(u => u.Id == user, ct, false) is { } found ? DisplayNameOf(found) : null;
        var status = x.Status == OpenStatus && x.ExpiresOn <= DateTime.UtcNow ? ExpiredStatus : x.Status;
        return new(x.Id, x.StoreId, store.Name, x.SaleId, x.SaleReceiptNumber, x.Code, x.Kind, x.Currency, x.AmountCents, VoucherLines(x), x.Reason,
            x.IsException, status, x.ExpiresOn, x.CreatedOn, await NameAsync(x.IssuedById) ?? "", await NameAsync(x.RedeemedById), x.RedeemedOn, x.RefundId);
    }

    private static VoucherLineView[] VoucherLines(AlphaReturnVoucher voucher) => JsonSerializer.Deserialize<VoucherLineView[]>(voucher.LinesJson) ?? [];

    private static DateOnly LocalDate(DateTime utc, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone));

    private static ReturnPolicyView MapPolicy(Organization x) => new(x.RefundWindowDays, x.ExchangeWindowDays, x.VoucherValidDays);
}
