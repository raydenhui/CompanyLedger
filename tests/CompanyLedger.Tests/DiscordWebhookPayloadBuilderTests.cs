using System.Text.Json;
using CompanyLedger.Core;

namespace CompanyLedger.Tests;

public sealed class DiscordWebhookPayloadBuilderTests
{
    [Fact]
    public void BuildAuditWebhook_ProducesValidEmbedJsonWithStock()
    {
        var chest = new ChestSnapshot(
            Gil: 24_814_682,
            ChestMrmCount: 400,
            BagMrmCount: 80,
            ChestCeruleumCount: 999,
            BagCeruleumCount: 101,
            CapturedAtUtc: DateTimeOffset.FromUnixTimeSeconds(1_700_000_000));

        var json = DiscordWebhookPayloadBuilder.BuildAuditWebhook("Astrovalian", chest, "nedyaR Sol", "Nightly check");
        using var doc = JsonDocument.Parse(json);
        var embed = doc.RootElement.GetProperty("embeds")[0];

        Assert.Contains("Astrovalian", embed.GetProperty("title").GetString());
        Assert.Equal("CompanyLedger", doc.RootElement.GetProperty("username").GetString());
        var fields = embed.GetProperty("fields");
        Assert.Equal(5, fields.GetArrayLength());
        Assert.Equal("24,814,682 Gil", fields[0].GetProperty("value").GetString());
        Assert.Equal("480 (20 repairs)", fields[1].GetProperty("value").GetString());
    }

    [Theory]
    [InlineData(100u, 550_100u, 0x2ECC71, "+550,000 Gil")]
    [InlineData(550_100u, 100u, 0xE74C3C, "-550,000 Gil")]
    public void BuildGilDeltaWebhook_UsesGreenForDepositsAndRedForWithdrawals(
        uint prev, uint next, int expectedColor, string expectedDeltaText)
    {
        var delta = new GilDeltaRecord(
            DateTimeOffset.UtcNow,
            prev,
            next,
            (long)next - prev);

        var json = DiscordWebhookPayloadBuilder.BuildGilDeltaWebhook("Astrovalian", delta, "Litah Larkspur");
        using var doc = JsonDocument.Parse(json);
        var embed = doc.RootElement.GetProperty("embeds")[0];

        Assert.Equal(expectedColor, embed.GetProperty("color").GetInt32());
        Assert.Equal(expectedDeltaText, embed.GetProperty("fields")[0].GetProperty("value").GetString());
    }

    [Fact]
    public void BuildFleetSummaryWebhook_ListsAllSubmarinesAndSalvage()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
        var subs = new[]
        {
            new SubmarineSnapshot(
                1, "Nebula", 120, "W+S+C+C+", "JORZ",
                (uint)(now.ToUnixTimeSeconds() - 10), 0, 0, 275_000, 275_000, [], now),
        };
        var chest = new ChestSnapshot(24_814_682, 240, 0, 500, 0, now);

        var json = DiscordWebhookPayloadBuilder.BuildFleetSummaryWebhook("Astrovalian", subs, chest, now);
        using var doc = JsonDocument.Parse(json);
        var embed = doc.RootElement.GetProperty("embeds")[0];
        var fields = embed.GetProperty("fields");

        Assert.Equal(2, fields.GetArrayLength());
        Assert.Contains("Ready!", fields[0].GetProperty("value").GetString());
        Assert.Contains("275,000 Gil", fields[0].GetProperty("value").GetString());
    }
}
