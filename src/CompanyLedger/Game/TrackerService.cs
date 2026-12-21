using System.Globalization;

namespace CompanyLedger.Game;

public sealed class TrackerService : IDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly IFramework _framework;
    private readonly IPlayerState _playerState;
    private readonly IClientState _clientState;
    private readonly IPluginLog _log;
    private readonly Configuration _config;
    private readonly CompanyChestReader _chestReader;
    private readonly WorkshopSubmersibleReader _subReader;
    private readonly ServerSyncClient _serverClient;
    private readonly MultiFcLedgerManager _ledgerManager;
    private readonly Dictionary<string, ChestDeltaTracker> _deltaTrackers = new(StringComparer.OrdinalIgnoreCase);

    private DateTimeOffset _lastPollUtc = DateTimeOffset.MinValue;
    private DateTimeOffset _lastSavedUtc = DateTimeOffset.MinValue;
    private readonly Dictionary<string, string> _lastServerSubSyncSignatures = new(StringComparer.OrdinalIgnoreCase);
    private bool _dirty;
    private bool _disposed;

    public TrackerService(
        IDalamudPluginInterface pluginInterface,
        IFramework framework,
        IPlayerState playerState,
        IClientState clientState,
        IPluginLog log,
        Configuration config,
        CompanyChestReader chestReader,
        WorkshopSubmersibleReader subReader,
        ServerSyncClient serverClient,
        MultiFcLedgerManager ledgerManager)
    {
        _pluginInterface = pluginInterface;
        _framework = framework;
        _playerState = playerState;
        _clientState = clientState;
        _log = log;
        _config = config;
        _chestReader = chestReader;
        _subReader = subReader;
        _serverClient = serverClient;
        _ledgerManager = ledgerManager;

        ActiveFcKey = FcProfileKey.FromFcId(_config.LastFcInfo?.Id ?? 0);
        _ = _config.GetOrCreateProfile(ActiveFcKey);

        _framework.Update += OnFrameworkUpdate;
    }

    public string ActiveFcKey { get; private set; }
    public FcProfileState ActiveProfile => _config.GetOrCreateProfile(ActiveFcKey);
    public bool IsInWorkshopNow { get; private set; }
    public bool IsChestGilLoadedNow { get; private set; }
    public string LastSyncStatus { get; private set; } = string.Empty;
    public DateTimeOffset? LastSyncTimeUtc { get; private set; }

    private ChestDeltaTracker GetDeltaTracker(FcProfileState profile)
    {
        if (!_deltaTrackers.TryGetValue(profile.FcKey, out var tracker))
        {
            tracker = new ChestDeltaTracker(50, profile.RecentGilDeltas);
            _deltaTrackers[profile.FcKey] = tracker;
        }
        return tracker;
    }

    public string CurrentCharacterName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(_config.DefaultMemberName))
                return _config.DefaultMemberName.Trim();
            return _playerState.IsLoaded && !string.IsNullOrWhiteSpace(_playerState.CharacterName)
                ? _playerState.CharacterName
                : "Officer";
        }
    }

    public void RefreshNow()
    {
        Poll(force: true);
    }

    private void OnFrameworkUpdate(IFramework _)
    {
        Poll(force: false);
    }

    private void Poll(bool force)
    {
        if (_disposed || !_clientState.IsLoggedIn)
            return;

        var now = DateTimeOffset.UtcNow;
        if (!force && (now - _lastPollUtc) < PollInterval)
            return;
        _lastPollUtc = now;

        try
        {
            var fc = _chestReader.ReadFreeCompanyInfo();
            if (fc is not null)
            {
                ActiveFcKey = FcProfileKey.FromFcId(fc.Id);
            }

            var profile = _config.GetOrCreateProfile(ActiveFcKey);
            var localStore = _ledgerManager.GetStore(ActiveFcKey);

            if (fc is not null && fc != profile.FcInfo)
            {
                profile.FcInfo = fc;
                _config.LastFcInfo = fc;
                _dirty = true;
            }

            var (chestGilLoaded, chest) = _chestReader.TryReadChestSnapshot(profile.LastChest);
            IsChestGilLoadedNow = chestGilLoaded;

            if (chest is not null)
            {
                if (chestGilLoaded)
                {
                    var deltaTracker = GetDeltaTracker(profile);
                    var delta = deltaTracker.Observe(chest.Gil, now);
                    if (delta is not null)
                    {
                        profile.RecentGilDeltas = deltaTracker.History.ToList();
                        _config.RecentGilDeltas = profile.RecentGilDeltas;
                        _dirty = true;
                        if (_config.SyncMode == StorageMode.StandaloneLocal)
                            localStore.RecordObservedDelta(delta.PreviousGil, delta.NewGil, CurrentCharacterName, delta.TimestampUtc);
                        else
                            SyncDeltaIfEnabled(profile, delta);
                    }
                }

                if (profile.LastChest is null ||
                    profile.LastChest.Gil != chest.Gil ||
                    profile.LastChest.ChestMrmCount != chest.ChestMrmCount ||
                    profile.LastChest.BagMrmCount != chest.BagMrmCount ||
                    profile.LastChest.ChestCeruleumCount != chest.ChestCeruleumCount ||
                    profile.LastChest.BagCeruleumCount != chest.BagCeruleumCount)
                {
                    profile.LastChest = chest;
                    _config.LastChest = chest;
                    localStore.RecordStockIfChanged(chest);
                    _dirty = true;
                }
            }

            var workshopEnabled = _config.EnableWorkshopTrackingGlobal && profile.EnableWorkshopTracking;
            if (workshopEnabled)
            {
                var workshopSubs = _subReader.TryReadWorkshopSubmarines();
                IsInWorkshopNow = workshopSubs is not null;
                if (workshopSubs is not null && workshopSubs.Count > 0)
                {
                    profile.CachedSubmarines = workshopSubs;
                    _config.CachedSubmarines = workshopSubs;
                    localStore.RecordSubmarineVoyages(workshopSubs, now);
                    SyncWorkshopIfEnabled(profile, workshopSubs, profile.LastChest, now);
                    _dirty = true;
                }
            }
            else
            {
                IsInWorkshopNow = false;
            }

            if (_dirty && (force || (now - _lastSavedUtc) >= TimeSpan.FromSeconds(15)))
            {
                _pluginInterface.SavePluginConfig(_config);
                _lastSavedUtc = now;
                _dirty = false;
            }
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "Error during CompanyLedger periodic poll.");
        }
    }

    private void SyncDeltaIfEnabled(FcProfileState profile, GilDeltaRecord delta)
    {
        if (_config.SyncMode != StorageMode.SelfHostedServer || !_config.AutoSyncServerOnDelta)
            return;

        var (url, key, fcId, fcGameId) = _config.ResolveServerSettings(profile);
        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(key))
            return;

        var req = new ServerDeltaRequest(
            ObservedAt: delta.TimestampUtc.ToString("O", CultureInfo.InvariantCulture),
            PreviousGil: delta.PreviousGil,
            NewGil: delta.NewGil,
            DeltaGil: delta.Delta,
            ObservedBy: CurrentCharacterName,
            Note: delta.Note ?? string.Empty);

        _ = Task.Run(async () =>
        {
            try
            {
                var res = await _serverClient.PostGilDeltaAsync(url, key, req, fcId: fcId, fcGameId: fcGameId).ConfigureAwait(false);
                LastSyncTimeUtc = DateTimeOffset.UtcNow;
                LastSyncStatus = res.Message;
                if (!res.Success)
                    _log.Warning("Server delta sync failed: {Message}", res.Message);
            }
            catch (Exception ex)
            {
                LastSyncStatus = $"Delta sync error: {ex.Message}";
                _log.Warning(ex, "Background server delta sync failed.");
            }
        });
    }

    private void SyncWorkshopIfEnabled(FcProfileState profile, List<SubmarineSnapshot> subs, ChestSnapshot? chest, DateTimeOffset now)
    {
        if (_config.SyncMode != StorageMode.SelfHostedServer || !_config.AutoSyncServerOnWorkshop)
            return;

        var (url, key, fcId, fcGameId) = _config.ResolveServerSettings(profile);
        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(key))
            return;

        var sig = BuildWorkshopSignature(subs, chest);
        if (_lastServerSubSyncSignatures.TryGetValue(profile.FcKey, out var prevSig) && sig == prevSig)
            return;
        _lastServerSubSyncSignatures[profile.FcKey] = sig;

        var req = BuildSubmarineSyncRequest(subs, chest, CurrentCharacterName, now);

        _ = Task.Run(async () =>
        {
            try
            {
                var res = await _serverClient.SyncSubmarinesAsync(url, key, req, fcId: fcId, fcGameId: fcGameId).ConfigureAwait(false);
                LastSyncTimeUtc = DateTimeOffset.UtcNow;
                LastSyncStatus = res.Message;
                if (!res.Success)
                    _log.Warning("Server workshop sync failed: {Message}", res.Message);
            }
            catch (Exception ex)
            {
                LastSyncStatus = $"Workshop sync error: {ex.Message}";
                _log.Warning(ex, "Background server workshop sync failed.");
            }
        });
    }

    public static ServerSubmarineSyncRequest BuildSubmarineSyncRequest(
        IReadOnlyList<SubmarineSnapshot> subs,
        ChestSnapshot? chest,
        string actor,
        DateTimeOffset now)
    {
        var fleet = subs.Select(static s => new ServerSubmarineDto(
            SlotIndex: s.SlotIndex,
            Name: s.Name,
            Rank: s.Rank,
            BuildCode: s.BuildCode,
            RouteCode: s.RouteCode,
            ReturnTimeUnix: s.ReturnTimeUnix,
            CurrentExp: s.CurrentExp,
            NextLevelExp: s.NextLevelExp,
            SalvagedAccessoriesGil: s.SalvagedAccessoriesGil,
            TotalVendorGil: s.TotalVendorGil,
            LastLoot: s.LastLoot.Select(static l => new ServerLootDto(
                l.ItemId, l.Name, l.Quantity, l.VendorPriceEach, l.IsHq)).ToList()))
            .ToList();

        var stock = chest is null
            ? null
            : new ServerStockDto(
                chest.ChestMrmCount,
                chest.BagMrmCount,
                chest.ChestCeruleumCount,
                chest.BagCeruleumCount);

        return new ServerSubmarineSyncRequest(
            CapturedAt: now.ToString("O", CultureInfo.InvariantCulture),
            CapturedBy: actor,
            Fleet: fleet,
            Stock: stock);
    }

    private static string BuildWorkshopSignature(List<SubmarineSnapshot> subs, ChestSnapshot? chest)
    {
        var parts = subs.Select(static s =>
            $"{s.SlotIndex}:{s.Name}:{s.Rank}:{s.BuildCode}:{s.RouteCode}:{s.ReturnTimeUnix}:{s.SalvagedAccessoriesGil}");
        var stockPart = chest is null ? "-" : $"{chest.TotalMrm}:{chest.TotalCeruleum}";
        return string.Join("|", parts) + "|" + stockPart;
    }

    public void Dispose()
    {
        _disposed = true;
        _framework.Update -= OnFrameworkUpdate;
        if (_dirty)
        {
            try
            {
                _pluginInterface.SavePluginConfig(_config);
            }
            catch (Exception ex)
            {
                _log.Warning(ex, "Failed to save configuration on dispose.");
            }
        }
    }
}
