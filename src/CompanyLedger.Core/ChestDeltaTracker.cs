namespace CompanyLedger.Core;

public sealed class ChestDeltaTracker
{
    private readonly int _maxHistory;
    private readonly List<GilDeltaRecord> _history = [];
    private uint? _lastObservedGil;

    public ChestDeltaTracker(int maxHistory = 50, IEnumerable<GilDeltaRecord>? initialHistory = null)
    {
        if (maxHistory <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxHistory));
        _maxHistory = maxHistory;

        if (initialHistory is not null)
        {
            _history.AddRange(initialHistory.Take(maxHistory));
            if (_history.Count > 0)
                _lastObservedGil = _history[0].NewGil;
        }
    }

    public uint? LastObservedGil => _lastObservedGil;

    public IReadOnlyList<GilDeltaRecord> History => _history;

    public void SeedBaseline(uint currentGil)
    {
        _lastObservedGil = currentGil;
    }

    public GilDeltaRecord? Observe(uint currentGil, DateTimeOffset timestampUtc)
    {
        if (_lastObservedGil is null)
        {
            _lastObservedGil = currentGil;
            return null;
        }

        var prev = _lastObservedGil.Value;
        if (prev == currentGil)
            return null;

        var record = new GilDeltaRecord(
            TimestampUtc: timestampUtc,
            PreviousGil: prev,
            NewGil: currentGil,
            Delta: (long)currentGil - prev);

        _lastObservedGil = currentGil;
        _history.Insert(0, record);
        if (_history.Count > _maxHistory)
            _history.RemoveRange(_maxHistory, _history.Count - _maxHistory);

        return record;
    }
}
