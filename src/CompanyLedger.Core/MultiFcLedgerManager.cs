namespace CompanyLedger.Core;

/// <summary>
/// Manages isolated per-FC LocalLedgerStore JSON files so alt FCs never overwrite each other's history.
/// Preserves existing single-FC history.json data automatically on first FC detection.
/// </summary>
public sealed class MultiFcLedgerManager
{
    private readonly string _configDirectory;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, LocalLedgerStore> _stores = new(StringComparer.OrdinalIgnoreCase);

    public MultiFcLedgerManager(string configDirectory)
    {
        _configDirectory = configDirectory;
    }

    public string LegacyHistoryPath => Path.Combine(_configDirectory, "history.json");

    public string GetStorePath(string fcKey)
    {
        var suffix = FcProfileKey.FileSafeSuffix(fcKey);
        if (string.IsNullOrEmpty(suffix))
            return LegacyHistoryPath;
        return Path.Combine(_configDirectory, $"history-{suffix}.json");
    }

    public LocalLedgerStore GetStore(string fcKey)
    {
        var key = string.IsNullOrWhiteSpace(fcKey) ? FcProfileKey.Default : fcKey.Trim();
        lock (_gate)
        {
            if (_stores.TryGetValue(key, out var existing))
                return existing;

            var targetPath = GetStorePath(key);
            if (!string.Equals(targetPath, LegacyHistoryPath, StringComparison.OrdinalIgnoreCase) &&
                !File.Exists(targetPath) &&
                File.Exists(LegacyHistoryPath) &&
                !HasAnyPerFcHistoryFile())
            {
                Directory.CreateDirectory(_configDirectory);
                File.Copy(LegacyHistoryPath, targetPath, overwrite: false);
            }

            var store = new LocalLedgerStore(targetPath);
            _stores[key] = store;
            return store;
        }
    }

    private bool HasAnyPerFcHistoryFile()
    {
        if (!Directory.Exists(_configDirectory))
            return false;
        return Directory.EnumerateFiles(_configDirectory, "history-*.json").Any();
    }
}
