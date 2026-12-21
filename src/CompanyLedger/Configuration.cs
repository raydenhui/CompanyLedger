namespace CompanyLedger;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public static readonly string[] DefaultIncomeCategories =
    [
        "Submarines / Workshop",
        "Donations",
        "Market Board / Crafting",
        "Events & Giveaways",
        "Others",
    ];

    public static readonly string[] DefaultExpenseCategories =
    [
        "Submarines / Workshop",
        "Housing",
        "FC Buffs & Consumables",
        "Events & Giveaways",
        "Others",
    ];

    public int Version { get; set; } = 3;

    public StorageMode SyncMode { get; set; } = StorageMode.StandaloneLocal;

    // Self-hosted CompanyLedger-Server global defaults (can be overridden per FC profile)
    public string ServerUrl { get; set; } = string.Empty;
    public string ServerApiKey { get; set; } = string.Empty;
    public bool AutoSyncServerOnDelta { get; set; } = true;
    public bool AutoSyncServerOnWorkshop { get; set; } = true;
    public bool EnableWorkshopTrackingGlobal { get; set; } = true;

    public string DefaultMemberName { get; set; } = string.Empty;

    public List<string> CustomIncomeCategories { get; set; } = [.. DefaultIncomeCategories];
    public List<string> CustomExpenseCategories { get; set; } = [.. DefaultExpenseCategories];

    // Multi-FC isolated snapshots & optional server workspace bindings keyed by "fc:<id>" or "default".
    public Dictionary<string, FcProfileState> FcProfiles { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // Legacy v2 single-FC caches kept for backward compatibility and migration.
    public FreeCompanyInfo? LastFcInfo { get; set; }
    public ChestSnapshot? LastChest { get; set; }
    public List<SubmarineSnapshot> CachedSubmarines { get; set; } = [];
    public List<GilDeltaRecord> RecentGilDeltas { get; set; } = [];

    public FcProfileState GetOrCreateProfile(string fcKey)
    {
        var key = string.IsNullOrWhiteSpace(fcKey) ? FcProfileKey.Default : fcKey.Trim();
        if (!FcProfiles.TryGetValue(key, out var profile))
        {
            profile = new FcProfileState { FcKey = key };
            FcProfiles[key] = profile;
        }
        return profile;
    }

    public (string Url, string ApiKey, string FcId, string FcGameId) ResolveServerSettings(FcProfileState profile)
    {
        var url = !string.IsNullOrWhiteSpace(profile.ServerUrlOverride)
            ? profile.ServerUrlOverride.Trim()
            : ServerUrl.Trim();
        var key = !string.IsNullOrWhiteSpace(profile.ServerApiKeyOverride)
            ? profile.ServerApiKeyOverride.Trim()
            : ServerApiKey.Trim();
        var fcId = profile.ServerFcId.Trim();
        var gameId = profile.FcInfo is not null && profile.FcInfo.Id > 0
            ? profile.FcInfo.Id.ToString(CultureInfo.InvariantCulture)
            : string.Empty;
        return (url, key, fcId, gameId);
    }

    public void MigrateToV3()
    {
        if (CustomIncomeCategories.Count == 0)
            CustomIncomeCategories = [.. DefaultIncomeCategories];
        if (CustomExpenseCategories.Count == 0)
            CustomExpenseCategories = [.. DefaultExpenseCategories];

        if (FcProfiles.Count == 0 &&
            (LastFcInfo is not null || LastChest is not null || CachedSubmarines.Count > 0 || RecentGilDeltas.Count > 0))
        {
            var key = FcProfileKey.FromFcId(LastFcInfo?.Id ?? 0);
            FcProfiles[key] = new FcProfileState
            {
                FcKey = key,
                FcInfo = LastFcInfo,
                LastChest = LastChest,
                CachedSubmarines = [.. CachedSubmarines],
                RecentGilDeltas = [.. RecentGilDeltas],
                EnableWorkshopTracking = EnableWorkshopTrackingGlobal,
            };
        }

        Version = 3;
    }
}
