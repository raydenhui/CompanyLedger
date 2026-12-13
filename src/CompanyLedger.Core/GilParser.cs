using System.Globalization;

namespace CompanyLedger.Core;

public static class GilParser
{
    public const long MaxGilAmount = 100_000_000_000L;

    public static bool TryParse(string? raw, out long gil, bool allowZero = false)
    {
        gil = 0;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        var s = raw.Trim()
            .Replace(",", string.Empty, StringComparison.Ordinal)
            .Replace("_", string.Empty, StringComparison.Ordinal)
            .Replace(" ", string.Empty, StringComparison.Ordinal);

        if (s.EndsWith("gil", StringComparison.OrdinalIgnoreCase))
            s = s[..^3];
        else if (s.EndsWith("g", StringComparison.OrdinalIgnoreCase))
            s = s[..^1];

        if (s.Length == 0)
            return false;

        long multiplier = 1;
        var last = char.ToLowerInvariant(s[^1]);
        if (last == 'k')
        {
            multiplier = 1_000;
            s = s[..^1];
        }
        else if (last == 'm')
        {
            multiplier = 1_000_000;
            s = s[..^1];
        }
        else if (last == 'b')
        {
            multiplier = 1_000_000_000;
            s = s[..^1];
        }

        if (s.Length == 0 || s.StartsWith('-') || s.StartsWith('+'))
            return false;

        if (!decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
            return false;

        if (multiplier == 1 && s.Contains('.'))
            return false;

        var scaled = decimal.Round(number * multiplier, 0, MidpointRounding.AwayFromZero);
        if (scaled < 0 || scaled > MaxGilAmount)
            return false;

        gil = (long)scaled;
        return allowZero ? gil >= 0 : gil > 0;
    }
}
