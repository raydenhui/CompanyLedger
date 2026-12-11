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
    private readonly SyncClient _syncClient;
    private readonly ServerSyncClient _serverClient;
    private readonly LocalLedgerStore _localStore;
    private readonly ChestDeltaTracker _deltaTracker;
    private readonly Dictionary<int, uint> _notifiedSubReturnTimes = [];

    private DateTimeOffset _lastPollUtc = DateTimeOffset.MinValue;
    private DateTimeOffset _lastSavedUtc = DateTimeOffset.MinValue;
    private string _lastServerSubSyncSignature = string.Empty;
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
        SyncClient syncClient,
        ServerSyncClient serverClient,
        LocalLedgerStore localStore)
    {
        _pluginInterface = pluginInterface;
        _framework = framework;
        _playerState = playerState;
        _clientState = clientState;
        _log = log;
        _config = config;
        _chestReader = chestReader;
        _subReader = subReader;
        _syncClient = syncClient;
        _serverClient = serverClient;
        _localStore = localStore;
        _deltaTracker = new ChestDeltaTracker(50, config.RecentGilDeltas);

        _framework.Update += OnFrameworkUpdate;
    }

    public bool IsInWorkshopNow { get; private set; }
    public bool IsChestGilLoadedNow { get; private set; }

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
            if (fc is not null && fc != _config.LastFcInfo)
            {
                _config.LastFcInfo = fc;
                _dirty = true;
            }

            var (chestGilLoaded, chest) = _chestReader.TryReadChestSnapshot(_config.LastChest);
            IsChestGilLoadedNow = chestGilLoaded;

            if (chest is not null)
            {
                if (chestGilLoaded)
                {
                    var delta = _deltaTracker.Observe(chest.Gil, now);
                    if (delta is not null)
                    {
                        _config.RecentGilDeltas = _deltaTracker.History.ToList();
                        _dirty = true;
                        SyncDeltaIfEnabled(delta);

                        if (_config.NotifyOnChestGilDelta &&
                            !string.IsNullOrWhiteSpace(_config.DiscordWebhookUrl) &&
                            Math.Abs(delta.Delta) >= _config.MinGilDeltaToNotify)
                        {
                            var fcName = _config.LastFcInfo?.Name ?? string.Empty;
                            var payload = DiscordWebhookPayloadBuilder.BuildGilDeltaWebhook(
                                fcName, delta, CurrentCharacterName);
                            FireWebhookInBackground(payload);
                        }
                    }
                }

                if (_config.LastChest is null ||
                    _config.LastChest.Gil != chest.Gil ||
                    _config.LastChest.ChestMrmCount != chest.ChestMrmCount ||
                    _config.LastChest.BagMrmCount != chest.BagMrmCount ||
                    _config.LastChest.ChestCeruleumCount != chest.ChestCeruleumCount ||
                    _config.LastChest.BagCeruleumCount != chest.BagCeruleumCount)
                {
                    _config.LastChest = chest;
                    _localStore.RecordStockIfChanged(chest);
                    _dirty = true;
                }
            }

            var workshopSubs = _subReader.TryReadWorkshopSubmarines();
            IsInWorkshopNow = workshopSubs is not null;
            if (workshopSubs is not null && workshopSubs.Count > 0)
            {
                _config.CachedSubmarines = workshopSubs;
                _localStore.RecordSubmarineVoyages(workshopSubs, now);
                SyncWorkshopIfEnabled(workshopSubs, _config.LastChest, now);
                _dirty = true;
            }

            CheckSubmarineReturns(now);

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

    private void SyncDeltaIfEnabled(GilDeltaRecord delta)
    {
        if (_config.SyncMode != StorageMode.SelfHostedServer ||
            !_config.AutoSyncServerOnDelta ||
            string.IsNullOrWhiteSpace(_config.ServerUrl) ||
            string.IsNullOrWhiteSpace(_config.ServerApiKey))
        {
            return;
        }

        var url = _config.ServerUrl;
        var key = _config.ServerApiKey;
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
                var res = await _serverClient.PostGilDeltaAsync(url, key, req).ConfigureAwait(false);
                if (!res.Success)
                    _log.Warning("Server delta sync failed: {Message}", res.Message);
            }
            catch (Exception ex)
            {
                _log.Warning(ex, "Background server delta sync failed.");
            }
        });
    }

    private void SyncWorkshopIfEnabled(List<SubmarineSnapshot> subs, ChestSnapshot? chest, DateTimeOffset now)
    {
        if (_config.SyncMode != StorageMode.SelfHostedServer ||
            !_config.AutoSyncServerOnWorkshop ||
            string.IsNullOrWhiteSpace(_config.ServerUrl) ||
            string.IsNullOrWhiteSpace(_config.ServerApiKey))
        {
            return;
        }

        var sig = BuildWorkshopSignature(subs, chest);
        if (sig == _lastServerSubSyncSignature)
            return;
        _lastServerSubSyncSignature = sig;

        var url = _config.ServerUrl;
        var key = _config.ServerApiKey;
        var req = BuildSubmarineSyncRequest(subs, chest, CurrentCharacterName, now);

        _ = Task.Run(async () =>
        {
            try
            {
                var res = await _serverClient.SyncSubmarinesAsync(url, key, req).ConfigureAwait(false);
                if (!res.Success)
                    _log.Warning("Server workshop sync failed: {Message}", res.Message);
            }
            catch (Exception ex)
            {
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

    private void CheckSubmarineReturns(DateTimeOffset now)
    {
        if (!_config.NotifyOnSubmarineReturn || string.IsNullOrWhiteSpace(_config.DiscordWebhookUrl))
            return;

        var nowUnix = now.ToUnixTimeSeconds();
        var fcName = _config.LastFcInfo?.Name ?? string.Empty;

        foreach (var sub in _config.CachedSubmarines)
        {
            if (sub.ReturnTimeUnix == 0)
                continue;

            if (sub.ReturnTimeUnix <= nowUnix)
            {
                if (_notifiedSubReturnTimes.TryGetValue(sub.SlotIndex, out var prevUnix) &&
                    prevUnix == sub.ReturnTimeUnix)
                {
                    continue;
                }

                _notifiedSubReturnTimes[sub.SlotIndex] = sub.ReturnTimeUnix;
                var payload = DiscordWebhookPayloadBuilder.BuildSubmarineReturnWebhook(fcName, sub);
                FireWebhookInBackground(payload);
            }
        }
    }

    private void FireWebhookInBackground(string jsonPayload)
    {
        var url = _config.DiscordWebhookUrl;
        _ = Task.Run(async () =>
        {
            try
            {
                var res = await _syncClient.PostDiscordWebhookAsync(url, jsonPayload).ConfigureAwait(false);
                if (!res.Success)
                    _log.Warning("Discord notification failed: {Message}", res.Message);
            }
            catch (Exception ex)
            {
                _log.Warning(ex, "Background Discord notification failed.");
            }
        });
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
