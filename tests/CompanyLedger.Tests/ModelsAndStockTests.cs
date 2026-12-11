using CompanyLedger.Core;

namespace CompanyLedger.Tests;

public sealed class ModelsAndStockTests
{
    [Fact]
    public void ChestSnapshot_CalculatesTotalsAndFullRepairCycles()
    {
        var snapshot = new ChestSnapshot(
            Gil: 12_500_000,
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
