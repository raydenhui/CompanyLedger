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

        if (remaining.TotalDays >= 1)
            return (false, $"{(int)remaining.TotalDays}d {remaining.Hours:D2}h");

        if (remaining.TotalHours >= 1)
            return (false, $"{(int)remaining.TotalHours}h {remaining.Minutes:D2}m");

        return (false, $"{Math.Max(1, (int)Math.Ceiling(remaining.TotalMinutes))}m");
    }
}
