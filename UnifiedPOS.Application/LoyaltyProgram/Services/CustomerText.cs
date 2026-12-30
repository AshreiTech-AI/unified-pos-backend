using System.Globalization;

namespace UnifiedPOS.Application.LoyaltyProgram.Services;

/// <summary>
/// Wording shown to customers: "points", "expires on", never "ledger", "lot" or "batch" (CLAUDE.md).
/// US English formatting regardless of the server culture.
/// </summary>
public static class CustomerText
{
    private static readonly CultureInfo _culture = CultureInfo.GetCultureInfo("en-US");

    public static string Points(int points) =>
        points == 1 ? "1 point" : $"{points.ToString("N0", _culture)} points";

    /// <summary>Money in the organization's currency, such as "PKR 1,250.00".</summary>
    public static string Money(long cents, string currency) => $"{currency} {(cents / 100m).ToString("N2", _culture)}";

    public static string Date(DateOnly date) => date.ToString("MMM d, yyyy", _culture);
}
