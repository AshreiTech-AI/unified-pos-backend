using PhoneNumbers;

namespace UnifiedPOS.Application.LoyaltyProgram.Services;

/// <summary>Phone numbers are stored in E.164 (CLAUDE.md rule 9). Numbers without a country code are taken as US, then as Pakistan (0315 …).</summary>
public static class Phones
{
    public const string DefaultRegion = "US";
    private static readonly string[] _regions = [DefaultRegion, "PK"];
    private static readonly PhoneNumberUtil _util = PhoneNumberUtil.GetInstance();

    /// <summary>The number in E.164 (<c>+13465550123</c>), or null when it isn't a valid phone number.</summary>
    public static string? ToE164(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }
        foreach (var region in _regions)
        {
            try
            {
                var number = _util.Parse(input, region);
                if (_util.IsValidNumber(number))
                {
                    return _util.Format(number, PhoneNumberFormat.E164);
                }
            }
            catch (NumberParseException)
            {
                return null;
            }
        }
        return null;
    }

    public static string Last4(string phoneE164) => phoneE164[^4..];
}
