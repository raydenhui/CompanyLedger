using CompanyLedger.Core;

namespace CompanyLedger.Tests;

public sealed class ModelsAndStockTests
{
    [Fact]
    public void ChestSnapshot_CalculatesTotalsAndFullRepairCycles()
    {
        var snapshot = new ChestSnapshot(
            Gil: 24_814_682,
            ChestMrmCount: 400,
            BagMrmCount: 85,
            ChestCeruleumCount: 999,
            BagCeruleumCount: 120,
            CapturedAtUtc: DateTimeOffset.UtcNow);

        Assert.Equal(485, snapshot.TotalMrm);
        Assert.Equal(1119, snapshot.TotalCeruleum);
        Assert.Equal(20, snapshot.FullRepairCyclesLeft);
    }

    [Fact]
    public void AstrovalianDefaults_ContainAllVerifiedEntryIds()
    {
        var fields = FormFieldMapping.AstrovalianDefaults();
        Assert.Equal("entry.1583294241", fields.TransactionType);
        Assert.Equal("entry.1244369092", fields.DepositMember);
        Assert.Equal("entry.565130627", fields.LoanAction);
        Assert.Equal("entry.1402640220", fields.IncomeCategory);
        Assert.Equal("entry.118052979", fields.ExpenseCategory);
    }

    [Fact]
    public void SubmarineReturnWebhook_FormatsBuildRouteAndSalvage()
    {
        var sub = new SubmarineSnapshot(
            SlotIndex: 2,
            Name: "Aetherwing",
            Rank: 115,
            BuildCode: "W+S+U+C+",
            RouteCode: "MROJ",
            ReturnTimeUnix: 1_700_000_000,
            CurrentExp: 1000,
            NextLevelExp: 2000,
            SalvagedAccessoriesGil: 345_000,
            TotalVendorGil: 349_200,
            LastLoot: [],
            CapturedAtUtc: DateTimeOffset.FromUnixTimeSeconds(1_700_000_000));

        var json = DiscordWebhookPayloadBuilder.BuildSubmarineReturnWebhook("Astrovalian", sub);
        Assert.Contains("Aetherwing (Rank 115)", json);
        Assert.Contains("MROJ", json);
        Assert.Contains("345,000 Gil", json);
    }

    [Fact]
    public void ChestDeltaTracker_InitialHistorySeedsLastObservedGil()
    {
        var existing = new GilDeltaRecord(DateTimeOffset.UtcNow, 100, 500, 400);
        var tracker = new ChestDeltaTracker(10, [existing]);

        Assert.Equal(500u, tracker.LastObservedGil);
        var next = tracker.Observe(750, DateTimeOffset.UtcNow);
        Assert.NotNull(next);
        Assert.Equal(250, next!.Delta);
    }
}
