using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.InsightsDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    private const int CashierTopProducts = 5;

    // A cashier's own sales only, at their store and in the organization's currency. The previous period is the same
    // length immediately before; "today" compares with the same weekday a week earlier up to the same time of day.
    public async Task<ResponseMessage> CashierDashboardAsync(string period, CancellationToken ct)
    {
        var actor = await ActorAsync(ct);
        if (actor.Role != UserRole.Cashier || actor.Locations.Count != 1) throw PosException.Forbidden();
        var store = await StoreScopeAsync(OrgId, actor.Locations.Single().LocationId, false, ct);
        var currency = await OrganizationCurrencyAsync(OrgId, ct);
        var zone = await ZoneAsync(store.Id, ct);
        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(now, zone));
        var startDate = period switch
        {
            "today" => today,
            "week" => today.AddDays(-(((int)today.DayOfWeek + 6) % 7)),
            "month" => new DateOnly(today.Year, today.Month, 1),
            _ => throw PosException.Invalid("period must be today, week or month.")
        };
        var from = LocalMidnightUtc(startDate, zone);
        var to = now > from ? now : from.AddTicks(1);
        var (previousFrom, previousTo) = period == "today" ? (from.AddDays(-7), to.AddDays(-7)) : (from - (to - from), from);
        var current = new ReportScope(OrgId, store.Id, null, ActorId, from, to);
        var previous = new ReportScope(OrgId, store.Id, null, ActorId, previousFrom, previousTo);

        var sales = (await Repository.SalesBucketsAsync(current, "slot", ct)).Where(x => x.Currency == currency).ToArray();
        var oldSales = (await Repository.SalesBucketsAsync(previous, "slot", ct)).Where(x => x.Currency == currency).ToArray();
        var refunds = (await Repository.RefundBucketsAsync(current, "slot", ct)).Where(x => x.Currency == currency).ToArray();
        var oldRefunds = (await Repository.RefundBucketsAsync(previous, "slot", ct)).Where(x => x.Currency == currency).ToArray();

        var (gross, count) = (sales.Sum(x => x.TotalCents), sales.Sum(x => x.TransactionCount));
        var (oldGross, oldCount) = (oldSales.Sum(x => x.TotalCents), oldSales.Sum(x => x.TransactionCount));
        var refunded = refunds.Sum(x => x.AmountCents);

        var keys = SeriesBuckets(period, startDate, today);
        var previousStart = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(previousFrom, zone));
        long[] Fold(SalesBucket[] s, RefundBucket[] r, DateOnly start) => FoldSeries(s, r,
            x => SeriesIndex(period, start, DateOnly.FromDateTime(LocalTime(x, zone)), LocalTime(x, zone).Hour), keys.Length);
        var series = Fold(sales, refunds, startDate);
        var oldSeries = Fold(oldSales, oldRefunds, previousStart);

        var top = await Repository.TopProductsAsync(current, CashierTopProducts, ct);

        return ResponseMessage.Ok(new CashierDashboardView(period, currency, zone.Id, from, to,
            Compare(gross - refunded, oldGross - oldRefunds.Sum(x => x.AmountCents)), Compare(count, oldCount),
            Compare(count == 0 ? 0 : Math.Max(0, gross - refunded) / count, oldCount == 0 ? 0 : Math.Max(0, oldGross - oldRefunds.Sum(x => x.AmountCents)) / oldCount),
            Compare(Math.Max(0, sales.Sum(x => x.UnitCount) - refunds.Sum(x => x.UnitCount)), Math.Max(0, oldSales.Sum(x => x.UnitCount) - oldRefunds.Sum(x => x.UnitCount))),
            Math.Max(0, sales.Sum(x => x.CashCents) - refunds.Sum(x => x.CashCents)), Math.Max(0, sales.Sum(x => x.CardCents) - refunds.Sum(x => x.CardCents)), refunded, refunds.Sum(x => x.RefundCount + x.VoidCount),
            keys.Select((key, i) => new SeriesPoint(key, series[i], oldSeries[i])).ToArray(),
            top.Where(x => x.Currency == currency).ToArray()));
    }
}
