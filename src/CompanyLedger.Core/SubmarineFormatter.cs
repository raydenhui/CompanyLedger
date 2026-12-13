namespace CompanyLedger.Core;

public static class SubmarineFormatter
{
    public static string FormatPartClass(ushort classId) => classId switch
    {
        1 => "W",
        2 => "U",
        3 => "S",
        4 => "C",
        5 => "Y",
        6 => "W+",
        7 => "U+",
        8 => "S+",
        9 => "C+",
        10 => "Y+",
        _ => "?",
    };

    public static string FormatBuildCode(
        ushort hullClass,
        ushort sternClass,
        ushort bowClass,
        ushort bridgeClass)
    {
        if (hullClass == 0 && sternClass == 0 && bowClass == 0 && bridgeClass == 0)
            return "-";

        return string.Concat(
            FormatPartClass(hullClass),
            FormatPartClass(sternClass),
            FormatPartClass(bowClass),
            FormatPartClass(bridgeClass));
    }

    public static string FormatRoute(IEnumerable<string?> sectorLocations)
    {
        var tokens = sectorLocations
            .Select(static s => (s ?? string.Empty).Trim())
            .Where(static s => s.Length > 0)
            .ToArray();

        return tokens.Length == 0 ? "-" : string.Concat(tokens);
    }

    public static (bool IsReady, string Label) FormatReturnStatus(
        uint returnTimeUnix,
        DateTimeOffset nowUtc)
    {
        if (returnTimeUnix == 0)
            return (false, "Idle");

        var returnAt = DateTimeOffset.FromUnixTimeSeconds(returnTimeUnix);
        var remaining = returnAt - nowUtc;
        if (remaining <= TimeSpan.Zero)
            return (true, "Ready!");

        var totalMinutes = Math.Max(1, (int)Math.Ceiling(remaining.TotalMinutes));
        var totalHours = totalMinutes / 60;
        var mins = totalMinutes % 60;
        var days = totalHours / 24;
        var hours = totalHours % 24;

        if (days >= 1)
            return (false, $"{days}d {hours:D2}h");

        if (totalHours >= 1)
            return (false, $"{totalHours}h {mins:D2}m");

        return (false, $"{totalMinutes}m");
    }

    public static string FormatReturnLocalTime(
        uint returnTimeUnix,
        TimeZoneInfo? timeZone = null,
        DateTimeOffset? nowRef = null)
    {
        if (returnTimeUnix == 0)
            return "-";

        var tz = timeZone ?? TimeZoneInfo.Local;
        var returnLocal = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeSeconds(returnTimeUnix), tz);
        var nowLocal = TimeZoneInfo.ConvertTime(nowRef ?? DateTimeOffset.UtcNow, tz);
        return returnLocal.Date == nowLocal.Date
            ? returnLocal.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)
            : returnLocal.ToString("MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
    }
}
