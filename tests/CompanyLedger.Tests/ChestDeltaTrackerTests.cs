using CompanyLedger.Core;

namespace CompanyLedger.Tests;

public sealed class ChestDeltaTrackerTests
{
    [Fact]
    public void Observe_IgnoresFirstSampleThenTracksPositiveAndNegativeChanges()
    {
        var tracker = new ChestDeltaTracker(maxHistory: 3);
        var t0 = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);

        Assert.Null(tracker.Observe(24_814_682, t0));
        Assert.Null(tracker.Observe(24_814_682, t0.AddSeconds(5)));

        var d1 = tracker.Observe(25_264_682, t0.AddSeconds(10));
        Assert.NotNull(d1);
        Assert.Equal(450_000, d1!.Delta);
        Assert.Equal(24_814_682u, d1.PreviousGil);
        Assert.Equal(25_264_682u, d1.NewGil);

        var d2 = tracker.Observe(24_000_000, t0.AddSeconds(20));
        Assert.NotNull(d2);
        Assert.Equal(-1_264_682, d2!.Delta);

        // Newest first
        Assert.Equal(2, tracker.History.Count);
        Assert.Equal(d2, tracker.History[0]);
        Assert.Equal(d1, tracker.History[1]);
    }

    [Fact]
    public void Observe_EnforcesMaxHistoryBound()
    {
        var tracker = new ChestDeltaTracker(maxHistory: 2);
        var t = DateTimeOffset.UtcNow;

        tracker.SeedBaseline(100);
        tracker.Observe(200, t.AddSeconds(1));
        tracker.Observe(300, t.AddSeconds(2));
        tracker.Observe(400, t.AddSeconds(3));

        Assert.Equal(2, tracker.History.Count);
        Assert.Equal(400u, tracker.History[0].NewGil);
        Assert.Equal(300u, tracker.History[1].NewGil);
    }
}
