namespace CompanyLedger;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    public string FormBaseUrl { get; set; } = FormUrlBuilder.DefaultAstrovalianFormUrl;
    public FormFieldMapping FormFields { get; set; } = FormFieldMapping.AstrovalianDefaults();
    public string SheetUrl { get; set; } =
        "https://docs.google.com/spreadsheets/d/14WAb2dT7nXXVAeACC-okqUYPxAVRsWss0eU5a5tEOn8/edit";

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
