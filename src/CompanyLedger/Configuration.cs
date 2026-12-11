namespace CompanyLedger;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 2;

    public StorageMode SyncMode { get; set; } = StorageMode.StandaloneLocal;

    // Self-hosted CompanyLedger-Server settings
    public string ServerUrl { get; set; } = string.Empty;
    public string ServerApiKey { get; set; } = string.Empty;
    public bool AutoSyncServerOnDelta { get; set; } = true;
    public bool AutoSyncServerOnWorkshop { get; set; } = true;

    public string DefaultMemberName { get; set; } = string.Empty;

    // Persisted caches so data stays visible outside Workshop / away from Company Chest
    public FreeCompanyInfo? LastFcInfo { get; set; }
    public ChestSnapshot? LastChest { get; set; }
    public List<SubmarineSnapshot> CachedSubmarines { get; set; } = [];
    public List<GilDeltaRecord> RecentGilDeltas { get; set; } = [];
}
