using System.Globalization;
using System.Text.Json;

namespace CompanyLedger.Core;

public static class DiscordWebhookPayloadBuilder
{
    private const int ColorGreen = 0x2ECC71;
    private const int ColorRed = 0xE74C3C;
    private const int ColorBlue = 0x3498DB;
    private const int ColorTeal = 0x1ABC9C;

    public static string BuildAuditWebhook(
        string fcName,
        ChestSnapshot chest,
        string characterName,
        string? notes = null)
    {
        var fields = new List<object>
        {
            new { name = "Company Chest Gil", value = $"{chest.Gil:N0} Gil", inline = true },
            new { name = "MRM Stock", value = $"{chest.TotalMrm:N0} ({chest.FullRepairCyclesLeft} repairs)", inline = true },
            new { name = "Ceruleum Tanks", value = $"{chest.TotalCeruleum:N0}", inline = true },
            new { name = "Captured By", value = string.IsNullOrWhiteSpace(characterName) ? "Unknown" : characterName, inline = true },
        };
        if (!string.IsNullOrWhiteSpace(notes))
            fields.Add(new { name = "Notes", value = notes.Trim(), inline = false });

        return SerializeWebhook(
            title: $"{DisplayFc(fcName)} — In-Game Chest Snapshot",
            description: "Live Company Chest audit captured from FFXIV.",
            color: ColorBlue,
            fields: fields,
            timestamp: chest.CapturedAtUtc);
    }

    public static string BuildGilDeltaWebhook(
        string fcName,
        GilDeltaRecord delta,
        string characterName)
    {
        var isPositive = delta.Delta >= 0;
        var sign = isPositive ? "+" : "-";
        var absDelta = Math.Abs(delta.Delta);
        var fields = new List<object>
        {
            new { name = "Change", value = $"{sign}{absDelta:N0} Gil", inline = true },
            new { name = "New Balance", value = $"{delta.NewGil:N0} Gil", inline = true },
            new { name = "Previous Balance", value = $"{delta.PreviousGil:N0} Gil", inline = true },
            new { name = "Observed By", value = string.IsNullOrWhiteSpace(characterName) ? "Unknown" : characterName, inline = true },
        };

        return SerializeWebhook(
            title: $"{DisplayFc(fcName)} — Company Chest Gil Changed",
            description: isPositive ? "Gil was deposited into the Company Chest." : "Gil was withdrawn from the Company Chest.",
            color: isPositive ? ColorGreen : ColorRed,
            fields: fields,
            timestamp: delta.TimestampUtc);
    }

    public static string BuildSubmarineReturnWebhook(
        string fcName,
        SubmarineSnapshot sub)
    {
        var fields = new List<object>
        {
            new { name = "Submarine", value = $"{sub.Name} (Rank {sub.Rank})", inline = true },
            new { name = "Build", value = sub.BuildCode, inline = true },
            new { name = "Route", value = sub.RouteCode, inline = true },
            new { name = "Est. Salvage Accessories", value = $"{sub.SalvagedAccessoriesGil:N0} Gil", inline = true },
        };

        return SerializeWebhook(
            title: $"{DisplayFc(fcName)} — Submersible Returned!",
            description: $"**{sub.Name}** has returned from sector exploration (`{sub.RouteCode}`).",
            color: ColorTeal,
            fields: fields,
            timestamp: sub.CapturedAtUtc);
    }

    public static string BuildFleetSummaryWebhook(
        string fcName,
        IReadOnlyList<SubmarineSnapshot> subs,
        ChestSnapshot? chest,
        DateTimeOffset nowUtc)
    {
        var fields = new List<object>();
        foreach (var sub in subs)
        {
            var (_, status) = SubmarineFormatter.FormatReturnStatus(sub.ReturnTimeUnix, nowUtc);
            var lootNote = sub.SalvagedAccessoriesGil > 0
                ? $" · Salvage: {sub.SalvagedAccessoriesGil:N0} Gil"
                : string.Empty;
            fields.Add(new
            {
                name = $"Sub {sub.SlotIndex}: {sub.Name} (R{sub.Rank})",
                value = $"`{sub.BuildCode}` · Route `{sub.RouteCode}` · **{status}**{lootNote}",
                inline = false,
            });
        }

        if (chest is not null)
        {
            fields.Add(new
            {
                name = "Workshop Consumables",
                value = string.Format(
                    CultureInfo.InvariantCulture,
                    "MRM: **{0:N0}** ({1} repairs) · Ceruleum: **{2:N0}** · Chest Gil: **{3:N0}**",
                    chest.TotalMrm,
                    chest.FullRepairCyclesLeft,
                    chest.TotalCeruleum,
                    chest.Gil),
                inline = false,
            });
        }

        return SerializeWebhook(
            title: $"{DisplayFc(fcName)} — Submersible Fleet Status",
            description: $"{subs.Count} active submersible(s) synced from Company Workshop.",
            color: ColorTeal,
            fields: fields,
            timestamp: nowUtc);
    }

    private static string DisplayFc(string fcName) =>
        string.IsNullOrWhiteSpace(fcName) ? "Free Company" : fcName.Trim();

    private static string SerializeWebhook(
        string title,
        string description,
        int color,
        IReadOnlyList<object> fields,
        DateTimeOffset timestamp)
    {
        var payload = new
        {
            username = "CompanyLedger",
            embeds = new[]
            {
                new
                {
                    title,
                    description,
                    color,
                    fields,
                    timestamp = timestamp.ToString("O", CultureInfo.InvariantCulture),
                    footer = new { text = "CompanyLedger • FFXIV Dalamud Plugin" },
                },
            },
        };
        return JsonSerializer.Serialize(payload);
    }
}
