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

    // Temporary Google Sheets / Forms settings (open-source neutral defaults)
    public string FormBaseUrl { get; set; } = string.Empty;
    public FormFieldMapping FormFields { get; set; } = FormFieldMapping.AstrovalianDefaults();
    public string SheetUrl { get; set; } = string.Empty;

    public string AppsScriptWebAppUrl { get; set; } = string.Empty;
    public string AppsScriptToken { get; set; } = string.Empty;

    public string DiscordWebhookUrl { get; set; } = string.Empty;
    public bool NotifyOnChestGilDelta { get; set; } = false;
    public bool NotifyOnSubmarineReturn { get; set; } = false;
    public long MinGilDeltaToNotify { get; set; } = 100_000;

    public string DefaultMemberName { get; set; } = string.Empty;

    // Persisted caches so data stays visible outside Workshop / away from Company Chest
    public FreeCompanyInfo? LastFcInfo { get; set; }
    public ChestSnapshot? LastChest { get; set; }
    public List<SubmarineSnapshot> CachedSubmarines { get; set; } = [];
    public List<GilDeltaRecord> RecentGilDeltas { get; set; } = [];
}
