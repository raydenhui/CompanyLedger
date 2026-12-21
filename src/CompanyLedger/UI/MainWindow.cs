using CompanyLedger.Game;

namespace CompanyLedger.UI;

public sealed class MainWindow : Window
{
    private static readonly TransactionKind[] TransactionKinds = Enum.GetValues<TransactionKind>();
    private static readonly string[] TransactionKindNames = Enum.GetNames<TransactionKind>();

    private static readonly string[] SyncModeLabels =
    [
        "Standalone (PC Local)",
        "CompanyLedger-Server (Companion)",
    ];

    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly Configuration _config;
    private readonly TrackerService _tracker;
    private readonly ServerSyncClient _serverClient;
    private readonly MultiFcLedgerManager _ledgerManager;

    private string _selectedFcKey = string.Empty;
    private string _newCategoryText = string.Empty;
    private int _newCategoryKindIdx;
    private string _auditNotes = string.Empty;
    private string _statusMessage = string.Empty;
    private bool _statusIsError;
    private bool _syncBusy;

    // Quick Log form state (Standalone mode)
    private int _txKindIndex = 1; // Income by default
    private int _incomeCategoryIdx;
    private int _expenseCategoryIdx;
    private string _logMember = string.Empty;
    private string _logAmountText = string.Empty;
    private string _logDate = DateTimeOffset.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private string _logDetails = string.Empty;
    private long _pendingDeltaId;
    private int _historySubTab;

    // Cached local history views refreshed only when FC key or LocalLedgerStore.Revision changes.
    private string _cachedFcKey = string.Empty;
    private long _cachedLocalRevision = -1;
    private LocalOverviewStats? _cachedOverview;
    private LocalFleetStats? _cachedFleetStats;
    private IReadOnlyList<LocalTransactionRecord> _cachedLocalTxs = [];
    private IReadOnlyList<LocalAuditRecord> _cachedLocalAudits = [];
    private IReadOnlyList<LocalVoyageRecord> _cachedLocalVoyages = [];
    private IReadOnlyList<LocalObservedDelta> _cachedLocalDeltas = [];

    public MainWindow(
        IDalamudPluginInterface pluginInterface,
        Configuration config,
        TrackerService tracker,
        ServerSyncClient serverClient,
        MultiFcLedgerManager ledgerManager)
        : base("CompanyLedger — FC Finance & Submersibles###CompanyLedgerMain")
    {
        _pluginInterface = pluginInterface;
        _config = config;
        _tracker = tracker;
        _serverClient = serverClient;
        _ledgerManager = ledgerManager;
        _selectedFcKey = _tracker.ActiveFcKey;

        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(680, 440),
            MaximumSize = new Vector2(1440, 1020),
        };
    }

    private string EffectiveFcKey
    {
        get
        {
            if (string.IsNullOrWhiteSpace(_selectedFcKey) || !_config.FcProfiles.ContainsKey(_selectedFcKey))
                _selectedFcKey = _tracker.ActiveFcKey;
            return _selectedFcKey;
        }
    }

    private FcProfileState SelectedProfile => _config.GetOrCreateProfile(EffectiveFcKey);

    private LocalLedgerStore SelectedStore => _ledgerManager.GetStore(EffectiveFcKey);

    private bool WorkshopEnabledForSelected =>
        _config.EnableWorkshopTrackingGlobal && SelectedProfile.EnableWorkshopTracking;

    public override void Draw()
    {
        DrawHeaderBar();
        ImGui.Separator();

        if (_config.SyncMode == StorageMode.SelfHostedServer)
            DrawCompanionTabs();
        else
            DrawStandaloneTabs();
    }

    private void DrawStandaloneTabs()
    {
        if (!ImGui.BeginTabBar("##CompanyLedgerStandaloneTabs"))
            return;

        if (ImGui.BeginTabItem("Overview"))
        {
            DrawStandaloneOverviewTab();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("Log & History"))
        {
            DrawStandaloneLogAndHistoryTab();
            ImGui.EndTabItem();
        }

        if (WorkshopEnabledForSelected && ImGui.BeginTabItem("Workshop"))
        {
            DrawStandaloneWorkshopTab();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("Settings"))
        {
            DrawSettingsTab();
            ImGui.EndTabItem();
        }

        ImGui.EndTabBar();
    }

    private void DrawCompanionTabs()
    {
        if (!ImGui.BeginTabBar("##CompanyLedgerCompanionTabs"))
            return;

        if (ImGui.BeginTabItem("Companion"))
        {
            DrawCompanionMonitorTab();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("Settings"))
        {
            DrawSettingsTab();
            ImGui.EndTabItem();
        }

        ImGui.EndTabBar();
    }

    private void DrawHeaderBar()
    {
        var profile = SelectedProfile;
        var fc = profile.FcInfo;
        var modeIdx = Math.Clamp((int)_config.SyncMode, 0, SyncModeLabels.Length - 1);
        var modeTag = SyncModeLabels[modeIdx];
        var isLive = string.Equals(profile.FcKey, _tracker.ActiveFcKey, StringComparison.OrdinalIgnoreCase);
        var fcLabel = fc is not null
            ? $"{fc.Name} (Rank {fc.Rank} · {fc.OnlineMembers}/{fc.TotalMembers} online) · [{modeTag}]"
            : $"Free Company info unavailable · [{modeTag}]";

        ImGui.TextUnformatted(fcLabel);
        if (_config.FcProfiles.Count > 1)
        {
            var keys = _config.FcProfiles.Keys.OrderBy(static k => k, StringComparer.OrdinalIgnoreCase).ToList();
            var labels = keys.Select(k =>
            {
                var p = _config.FcProfiles[k];
                var name = p.FcInfo?.Name ?? k;
                return string.Equals(k, _tracker.ActiveFcKey, StringComparison.OrdinalIgnoreCase)
                    ? $"{name} [LIVE]"
                    : name;
            }).ToArray();
            var selIdx = Math.Max(0, keys.FindIndex(k => string.Equals(k, EffectiveFcKey, StringComparison.OrdinalIgnoreCase)));
            ImGui.SetNextItemWidth(220f);
            if (ImGui.Combo("Active FC Profile", ref selIdx, labels, labels.Length))
            {
                _selectedFcKey = keys[selIdx];
                _cachedLocalRevision = -1;
            }
            ImGui.SameLine();
        }
        else if (!isLive)
        {
            ImGui.SameLine();
            ImGui.TextDisabled("[CACHED]");
        }

        ImGui.SameLine();
        if (ImGui.SmallButton("Refresh"))
            _tracker.RefreshNow();

        var (serverUrl, _, _, _) = _config.ResolveServerSettings(profile);
        if (_config.SyncMode == StorageMode.SelfHostedServer && !string.IsNullOrWhiteSpace(serverUrl))
        {
            ImGui.SameLine();
            if (ImGui.SmallButton("Open Web UI"))
                OpenExternalUrl(serverUrl.TrimEnd('/'));
        }

        if (!string.IsNullOrEmpty(_statusMessage))
        {
            var color = _statusIsError
                ? new Vector4(0.95f, 0.42f, 0.42f, 1f)
                : new Vector4(0.45f, 0.90f, 0.55f, 1f);
            ImGui.TextColored(color, _statusMessage);
        }
    }

    private void EnsureLocalCache()
    {
        var key = EffectiveFcKey;
        var store = SelectedStore;
        var rev = store.Revision;
        if (string.Equals(key, _cachedFcKey, StringComparison.OrdinalIgnoreCase) &&
            rev == _cachedLocalRevision && _cachedOverview is not null && _cachedFleetStats is not null)
            return;

        _cachedOverview = store.ComputeOverview();
        _cachedFleetStats = store.ComputeFleetStats();
        _cachedLocalTxs = store.GetTransactions();
        _cachedLocalAudits = store.GetAudits();
        _cachedLocalVoyages = store.GetVoyages();
        _cachedLocalDeltas = store.GetObservedDeltas();
        _cachedLocalRevision = rev;
        _cachedFcKey = key;
    }

    private void DrawLiveChestSummary(out ChestSnapshot? chest)
    {
        var profile = SelectedProfile;
        chest = profile.LastChest;
        var isLive = string.Equals(profile.FcKey, _tracker.ActiveFcKey, StringComparison.OrdinalIgnoreCase) && _tracker.IsChestGilLoadedNow;
        var loadedBadge = isLive ? "LIVE" : "CACHED";
        var gilText = chest is not null ? $"{chest.Gil:N0} Gil" : "Open Company Chest once in-game";

        ImGui.TextUnformatted($"Company Chest Gil [{loadedBadge}]: {gilText}");
        if (chest is not null)
        {
            ImGui.SameLine();
            if (ImGui.SmallButton("Copy Gil"))
                ImGui.SetClipboardText(chest.Gil.ToString(CultureInfo.InvariantCulture));

            ImGui.TextUnformatted(
                $"Magitek Repair Materials: {chest.TotalMrm} ({chest.ChestMrmCount} Chest + {chest.BagMrmCount} Bag) — ~{chest.FullRepairCyclesLeft} full 4-sub repair(s)");
            ImGui.TextUnformatted(
                $"Ceruleum Tanks: {chest.TotalCeruleum} ({chest.ChestCeruleumCount} Chest + {chest.BagCeruleumCount} Bag)");
        }
    }

    private void DrawCompanionMonitorTab()
    {
        DrawLiveChestSummary(out var chest);
        ImGui.Spacing();
        ImGui.TextUnformatted("Server Sync Companion");

        var profile = SelectedProfile;
        var (serverUrl, serverKey, _, _) = _config.ResolveServerSettings(profile);
        var hasServer = !string.IsNullOrWhiteSpace(serverUrl) && !string.IsNullOrWhiteSpace(serverKey);
        if (!hasServer)
        {
            ImGui.TextColored(new Vector4(0.95f, 0.72f, 0.25f, 1f), "Configure Server URL and plugin_sync API Key under Settings.");
        }
        else
        {
            var lastSyncTime = _tracker.LastSyncTimeUtc.HasValue
                ? _tracker.LastSyncTimeUtc.Value.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture)
                : "Not synced yet this session";
            var lastMsg = string.IsNullOrEmpty(_tracker.LastSyncStatus) ? "Waiting for Chest or Workshop observation." : _tracker.LastSyncStatus;
            ImGui.TextUnformatted($"Last Sync: {lastSyncTime} — {lastMsg}");

            ImGui.Spacing();
            ImGui.SetNextItemWidth(300f);
            ImGui.InputText("Audit Notes", ref _auditNotes, 200);
            ImGui.BeginDisabled(_syncBusy || chest is null);
            if (ImGui.Button("Send Chest Audit"))
            {
                if (chest is not null)
                    SendAuditToServer(chest);
            }
            ImGui.EndDisabled();

            if (WorkshopEnabledForSelected)
            {
                ImGui.SameLine();
                ImGui.BeginDisabled(_syncBusy || profile.CachedSubmarines.Count == 0);
                if (ImGui.Button("Sync Workshop Now"))
                    SendSubmarinesToServer();
                ImGui.EndDisabled();
            }

            ImGui.SameLine();
            if (ImGui.Button("Open Full Web Dashboard"))
                OpenExternalUrl(serverUrl.TrimEnd('/'));
        }

        if (WorkshopEnabledForSelected)
        {
            ImGui.Separator();
            DrawSubmarineTable(profile.CachedSubmarines, compact: true);
        }
    }

    private void DrawStandaloneOverviewTab()
    {
        EnsureLocalCache();
        DrawLiveChestSummary(out var chest);

        ImGui.Spacing();
        ImGui.SetNextItemWidth(280f);
        ImGui.InputText("Audit Notes", ref _auditNotes, 200);
        ImGui.BeginDisabled(chest is null);
        if (ImGui.Button("Save Local Chest Audit") && chest is not null)
            RecordLocalAudit(chest);
        ImGui.EndDisabled();

        ImGui.SameLine();
        if (ImGui.Button("Export Backup JSON"))
            ExportLocalBackupJson();

        ImGui.SameLine();
        if (ImGui.Button("Export Ledger CSV"))
            ExportLocalCsv();

        ImGui.Separator();

        var ov = _cachedOverview!;
        ImGui.TextUnformatted($"Local Ledger Summary ({ov.TotalRecords} entries):");
        ImGui.Columns(3, "##StandaloneKpis", false);
        ImGui.TextUnformatted($"Expected Chest: {ov.ChestBalanceGil:N0} Gil");
        ImGui.NextColumn();
        ImGui.TextUnformatted($"Member Deposits: {ov.MemberDepositsGil:N0} Gil");
        ImGui.NextColumn();
        ImGui.TextUnformatted($"Sub Net: {ov.SubNetGil:+#,##0;-#,##0;0} Gil");
        ImGui.Columns(1);

        if (ov.LatestAudit is not null)
        {
            ImGui.TextUnformatted(
                $"Latest Audit ({ov.LatestAudit.AuditDate}): {ov.LatestAudit.Status} · Variance {ov.LatestAudit.VarianceGil:+#,##0;-#,##0;0} Gil");
        }

        var unlinked = _cachedLocalDeltas.Where(static d => !d.Linked).Take(5).ToList();
        if (unlinked.Count > 0)
        {
            ImGui.Separator();
            ImGui.TextUnformatted("Observed Chest Gil Changes (Auto-Captured):");
            foreach (var d in unlinked)
            {
                var sign = d.DeltaGil >= 0 ? "+" : string.Empty;
                var ts = d.ObservedAtUtc.ToLocalTime().ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
                ImGui.Bullet();
                ImGui.TextUnformatted($"{ts}: {sign}{d.DeltaGil:N0} Gil -> {d.NewGil:N0} Gil");
                ImGui.SameLine();
                if (ImGui.SmallButton($"Prefill Log##delta{d.Id}"))
                {
                    _txKindIndex = Array.IndexOf(TransactionKinds, d.DeltaGil >= 0 ? TransactionKind.Income : TransactionKind.Expense);
                    _logAmountText = Math.Abs(d.DeltaGil).ToString(CultureInfo.InvariantCulture);
                    _logDate = d.ObservedAtUtc.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    _logDetails = $"Observed Chest delta ({sign}{d.DeltaGil:N0} Gil)";
                    _pendingDeltaId = d.Id;
                    SetStatus("Delta loaded into Log & History tab.", false);
                }
            }
        }
    }

    private void DrawStandaloneLogAndHistoryTab()
    {
        EnsureLocalCache();

        ImGui.TextUnformatted("Record Local Transaction (supports 450k, 1.5m, 1,250,000):");
        ImGui.SetNextItemWidth(160f);
        ImGui.Combo("Type", ref _txKindIndex, TransactionKindNames, TransactionKindNames.Length);
        var kind = TransactionKinds[Math.Clamp(_txKindIndex, 0, TransactionKinds.Length - 1)];

        string selectedCategory = string.Empty;
        if (kind == TransactionKind.Income)
        {
            var cats = _config.CustomIncomeCategories.Count > 0 ? _config.CustomIncomeCategories.ToArray() : Configuration.DefaultIncomeCategories;
            _incomeCategoryIdx = Math.Clamp(_incomeCategoryIdx, 0, cats.Length - 1);
            ImGui.SameLine();
            ImGui.SetNextItemWidth(210f);
            ImGui.Combo("Category", ref _incomeCategoryIdx, cats, cats.Length);
            selectedCategory = cats[_incomeCategoryIdx];
        }
        else if (kind == TransactionKind.Expense)
        {
            var cats = _config.CustomExpenseCategories.Count > 0 ? _config.CustomExpenseCategories.ToArray() : Configuration.DefaultExpenseCategories;
            _expenseCategoryIdx = Math.Clamp(_expenseCategoryIdx, 0, cats.Length - 1);
            ImGui.SameLine();
            ImGui.SetNextItemWidth(210f);
            ImGui.Combo("Category", ref _expenseCategoryIdx, cats, cats.Length);
            selectedCategory = cats[_expenseCategoryIdx];
        }
        else
        {
            ImGui.SameLine();
            ImGui.SetNextItemWidth(190f);
            ImGui.InputText("Member Name", ref _logMember, 128);
        }

        ImGui.SetNextItemWidth(170f);
        ImGui.InputText("Amount (Gil / 450k)", ref _logAmountText, 32);
        var validAmount = GilParser.TryParse(_logAmountText, out var parsedAmount);
        if (validAmount)
        {
            ImGui.SameLine();
            ImGui.TextDisabled($"= {parsedAmount:N0} Gil");
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(110f);
        ImGui.InputText("Date", ref _logDate, 16);

        long withdrawAvail = 0;
        var hasWithdrawMember = kind == TransactionKind.Withdrawal && !string.IsNullOrWhiteSpace(_logMember);
        if (hasWithdrawMember)
        {
            var memberSpan = _logMember.AsSpan().Trim();
            foreach (var existing in _cachedLocalTxs)
            {
                if (!existing.MemberName.AsSpan().Trim().Equals(memberSpan, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (existing.Kind == TransactionKind.Deposit) withdrawAvail += existing.AmountGil;
                else if (existing.Kind == TransactionKind.Withdrawal) withdrawAvail -= existing.AmountGil;
            }
            withdrawAvail = Math.Max(0L, withdrawAvail);

            if (withdrawAvail <= 0)
            {
                ImGui.TextColored(new Vector4(0.95f, 0.45f, 0.45f, 1f), "Available to withdraw: 0 Gil.");
            }
            else if (validAmount && parsedAmount > withdrawAvail)
            {
                ImGui.TextColored(new Vector4(0.95f, 0.45f, 0.45f, 1f), $"Exceeds deposit balance ({withdrawAvail:N0} Gil available).");
            }
            else
            {
                ImGui.TextDisabled($"Available to withdraw: {withdrawAvail:N0} Gil");
            }
        }

        ImGui.SetNextItemWidth(340f);
        ImGui.InputText("Details", ref _logDetails, 240);
        ImGui.SameLine();

        var canSave = validAmount &&
            (kind is TransactionKind.Income or TransactionKind.Expense || !string.IsNullOrWhiteSpace(_logMember)) &&
            (kind != TransactionKind.Withdrawal || parsedAmount <= withdrawAvail);
        ImGui.BeginDisabled(!canSave);
        if (ImGui.Button("Save Entry"))
        {
            var draft = new FinanceTransactionDraft(
                Kind: kind,
                MemberName: _logMember.Trim(),
                Category: selectedCategory,
                DateIso: string.IsNullOrWhiteSpace(_logDate) ? DateTimeOffset.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : _logDate.Trim(),
                AmountGil: parsedAmount,
                Details: _logDetails.Trim());

            try
            {
                var store = SelectedStore;
                store.AddTransaction(draft);
                if (_pendingDeltaId > 0)
                {
                    store.MarkDeltaLinked(_pendingDeltaId);
                    _pendingDeltaId = 0;
                }
                _logAmountText = string.Empty;
                _logDetails = string.Empty;
                SetStatus($"Saved {draft.Kind} ({draft.AmountGil:N0} Gil) locally.", false);
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message, true);
            }
        }
        ImGui.EndDisabled();

        ImGui.Separator();
        if (ImGui.RadioButton("Transactions", _historySubTab == 0)) _historySubTab = 0;
        ImGui.SameLine();
        if (ImGui.RadioButton("Chest Audits", _historySubTab == 1)) _historySubTab = 1;

        ImGui.Spacing();
        if (_historySubTab == 0)
            DrawLocalTransactionsTable();
        else
            DrawLocalAuditsTable();
    }

    private void DrawStandaloneWorkshopTab()
    {
        EnsureLocalCache();
        var subs = SelectedProfile.CachedSubmarines;
        var workshopBadge = _tracker.IsInWorkshopNow && string.Equals(SelectedProfile.FcKey, _tracker.ActiveFcKey, StringComparison.OrdinalIgnoreCase)
            ? "LIVE IN WORKSHOP"
            : "CACHED";
        ImGui.TextUnformatted($"Submersible Fleet [{workshopBadge}]");

        ImGui.SameLine();
        ImGui.BeginDisabled(subs.Count == 0);
        if (ImGui.Button("Save Voyages Locally"))
        {
            var added = SelectedStore.RecordSubmarineVoyages(subs);
            SetStatus($"Recorded {added} new voyage(s) in local history.", false);
        }
        ImGui.EndDisabled();

        ImGui.Spacing();
        DrawSubmarineTable(subs, compact: false);

        if (subs.Count > 0)
        {
            var totalSalvage = subs.Sum(static s => s.SalvagedAccessoriesGil);
            ImGui.Spacing();
            ImGui.TextUnformatted($"Total Last-Voyage Salvaged Accessories Value: {totalSalvage:N0} Gil");
            if (totalSalvage > 0)
            {
                ImGui.SameLine();
                if (ImGui.Button("Log Salvage as Income"))
                {
                    var draft = new FinanceTransactionDraft(
                        Kind: TransactionKind.Income,
                        MemberName: _tracker.CurrentCharacterName,
                        Category: "Submarines / Workshop",
                        DateIso: DateTimeOffset.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        AmountGil: totalSalvage,
                        Details: $"Submersible salvaged accessories ({subs.Count} subs)");
                    SelectedStore.AddTransaction(draft);
                    SetStatus($"Logged {totalSalvage:N0} Gil salvage income locally.", false);
                }
            }
        }

        ImGui.Separator();
        DrawLocalVoyagesTable(_cachedFleetStats!);
    }

    private void DrawSubmarineTable(IReadOnlyList<SubmarineSnapshot> subs, bool compact)
    {
        if (subs.Count == 0)
        {
            ImGui.TextDisabled("Enter your FC Company Workshop to read your 4 Submersibles automatically.");
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var colCount = compact ? 5 : 7;
        if (!ImGui.BeginTable("##SubTable", colCount, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg))
            return;

        ImGui.TableSetupColumn("Sub");
        ImGui.TableSetupColumn("Route");
        ImGui.TableSetupColumn("Countdown");
        ImGui.TableSetupColumn("Return (Local)");
        if (!compact)
        {
            ImGui.TableSetupColumn("Rank");
            ImGui.TableSetupColumn("Build");
        }
        ImGui.TableSetupColumn("Last Salvage");
        ImGui.TableHeadersRow();

        foreach (var sub in subs)
        {
            var (ready, statusText) = SubmarineFormatter.FormatReturnStatus(sub.ReturnTimeUnix, now);
            var localTime = SubmarineFormatter.FormatReturnLocalTime(sub.ReturnTimeUnix, TimeZoneInfo.Local, now);
            ImGui.TableNextRow();

            ImGui.TableSetColumnIndex(0);
            ImGui.TextUnformatted($"Sub {sub.SlotIndex}: {sub.Name}");

            ImGui.TableSetColumnIndex(1);
            ImGui.TextUnformatted(sub.RouteCode);

            ImGui.TableSetColumnIndex(2);
            if (ready)
                ImGui.TextColored(new Vector4(0.35f, 0.90f, 0.45f, 1f), statusText);
            else
                ImGui.TextUnformatted(statusText);

            ImGui.TableSetColumnIndex(3);
            ImGui.TextUnformatted(localTime);

            var nextCol = 4;
            if (!compact)
            {
                ImGui.TableSetColumnIndex(nextCol++);
                ImGui.TextUnformatted(sub.Rank.ToString(CultureInfo.InvariantCulture));
                ImGui.TableSetColumnIndex(nextCol++);
                ImGui.TextUnformatted(sub.BuildCode);
            }

            ImGui.TableSetColumnIndex(nextCol);
            ImGui.TextUnformatted(sub.SalvagedAccessoriesGil > 0
                ? $"{sub.SalvagedAccessoriesGil:N0} Gil"
                : "-");
        }

        ImGui.EndTable();
    }

    private void DrawLocalTransactionsTable()
    {
        var txs = _cachedLocalTxs;
        if (txs.Count == 0)
        {
            ImGui.TextDisabled("No local transactions recorded yet.");
            return;
        }

        if (!ImGui.BeginTable("##LocalTxTable", 6, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY, new Vector2(-1, -1)))
            return;

        ImGui.TableSetupColumn("Date");
        ImGui.TableSetupColumn("Type");
        ImGui.TableSetupColumn("Category");
        ImGui.TableSetupColumn("Member");
        ImGui.TableSetupColumn("Amount");
        ImGui.TableSetupColumn("Details");
        ImGui.TableHeadersRow();

        foreach (var tx in txs)
        {
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);
            ImGui.TextUnformatted(tx.TxDate);
            ImGui.TableSetColumnIndex(1);
            ImGui.TextUnformatted(tx.Kind.ToString());
            ImGui.TableSetColumnIndex(2);
            ImGui.TextUnformatted(tx.Category);
            ImGui.TableSetColumnIndex(3);
            ImGui.TextUnformatted(string.IsNullOrEmpty(tx.MemberName) ? "-" : tx.MemberName);
            ImGui.TableSetColumnIndex(4);
            var col = tx.ChestFlowGil >= 0
                ? new Vector4(0.40f, 0.90f, 0.55f, 1f)
                : new Vector4(0.95f, 0.52f, 0.52f, 1f);
            ImGui.TextColored(col, $"{tx.ChestFlowGil:+#,##0;-#,##0;0}");
            ImGui.TableSetColumnIndex(5);
            ImGui.TextUnformatted(tx.Details);
        }
        ImGui.EndTable();
    }

    private void DrawLocalAuditsTable()
    {
        var audits = _cachedLocalAudits;
        if (audits.Count == 0)
        {
            ImGui.TextDisabled("No local Chest Audits saved yet.");
            return;
        }

        if (!ImGui.BeginTable("##LocalAuditTable", 6, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY, new Vector2(-1, -1)))
            return;

        ImGui.TableSetupColumn("Date");
        ImGui.TableSetupColumn("By");
        ImGui.TableSetupColumn("Actual");
        ImGui.TableSetupColumn("Expected");
        ImGui.TableSetupColumn("Variance");
        ImGui.TableSetupColumn("Notes");
        ImGui.TableHeadersRow();

        foreach (var a in audits)
        {
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);
            ImGui.TextUnformatted(a.AuditDate);
            ImGui.TableSetColumnIndex(1);
            ImGui.TextUnformatted(a.AuditedBy);
            ImGui.TableSetColumnIndex(2);
            ImGui.TextUnformatted($"{a.ActualGil:N0} Gil");
            ImGui.TableSetColumnIndex(3);
            ImGui.TextUnformatted($"{a.ExpectedGil:N0} Gil");
            ImGui.TableSetColumnIndex(4);
            var col = a.VarianceGil == 0
                ? new Vector4(0.35f, 0.90f, 0.45f, 1f)
                : new Vector4(0.95f, 0.72f, 0.25f, 1f);
            ImGui.TextColored(col, $"{a.VarianceGil:+#,##0;-#,##0;0} Gil");
            ImGui.TableSetColumnIndex(5);
            ImGui.TextUnformatted(a.Notes);
        }
        ImGui.EndTable();
    }

    private void DrawLocalVoyagesTable(LocalFleetStats stats)
    {
        if (stats.PerRoute.Count > 0)
        {
            ImGui.TextUnformatted("Per-Route Salvage Averages:");
            foreach (var r in stats.PerRoute.Take(5))
            {
                ImGui.Bullet();
                ImGui.TextUnformatted($"Route {r.RouteCode}: {r.Voyages} voyage(s), avg {r.AverageSalvagedGil:N0} Gil (total {r.TotalSalvagedGil:N0} Gil)");
            }
            ImGui.Spacing();
        }

        var voyages = _cachedLocalVoyages;
        if (voyages.Count == 0)
        {
            ImGui.TextDisabled("Enter the Company Workshop with returning submarines to record voyage loot history.");
            return;
        }

        if (!ImGui.BeginTable("##LocalVoyagesTable", 5, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY, new Vector2(-1, -1)))
            return;

        ImGui.TableSetupColumn("Time (Local)");
        ImGui.TableSetupColumn("Submarine");
        ImGui.TableSetupColumn("Route");
        ImGui.TableSetupColumn("Salvage Gil");
        ImGui.TableSetupColumn("Loot Summary");
        ImGui.TableHeadersRow();

        foreach (var v in voyages)
        {
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);
            ImGui.TextUnformatted(v.CompletedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            ImGui.TableSetColumnIndex(1);
            ImGui.TextUnformatted(v.SubmarineName);
            ImGui.TableSetColumnIndex(2);
            ImGui.TextUnformatted(v.RouteCode);
            ImGui.TableSetColumnIndex(3);
            ImGui.TextUnformatted($"{v.SalvagedAccessoriesGil:N0} Gil");
            ImGui.TableSetColumnIndex(4);
            var lootText = string.Join(", ", v.Loot.Select(static l => $"{l.Quantity}x {l.Name}"));
            ImGui.TextUnformatted(string.IsNullOrEmpty(lootText) ? "-" : lootText);
        }
        ImGui.EndTable();
    }

    private void DrawSettingsTab()
    {
        var changed = false;

        var modeIdx = Math.Clamp((int)_config.SyncMode, 0, SyncModeLabels.Length - 1);
        if (ImGui.Combo("Storage & Sync Mode", ref modeIdx, SyncModeLabels, SyncModeLabels.Length))
        {
            _config.SyncMode = (StorageMode)modeIdx;
            changed = true;
        }

        var member = _config.DefaultMemberName;
        if (ImGui.InputText("Default Auditor / Member Name", ref member, 128))
        {
            _config.DefaultMemberName = member;
            changed = true;
        }

        var wsGlobal = _config.EnableWorkshopTrackingGlobal;
        if (ImGui.Checkbox("Enable Submarine / Workshop Tracking (disable if using AutoRetainer/SubmarineTracker)", ref wsGlobal))
        {
            _config.EnableWorkshopTrackingGlobal = wsGlobal;
            changed = true;
        }

        var profile = SelectedProfile;
        if (_config.SyncMode == StorageMode.SelfHostedServer)
        {
            ImGui.Separator();
            ImGui.TextUnformatted("CompanyLedger-Server Companion Settings (Global):");

            var serverUrl = _config.ServerUrl;
            if (ImGui.InputText("Server URL", ref serverUrl, 512))
            {
                _config.ServerUrl = serverUrl;
                changed = true;
            }

            var apiKey = _config.ServerApiKey;
            if (ImGui.InputText("Server API Key (plugin_sync)", ref apiKey, 256, ImGuiInputTextFlags.Password))
            {
                _config.ServerApiKey = apiKey;
                changed = true;
            }

            var autoDelta = _config.AutoSyncServerOnDelta;
            if (ImGui.Checkbox("Auto-sync Chest Gil deltas to server", ref autoDelta))
            {
                _config.AutoSyncServerOnDelta = autoDelta;
                changed = true;
            }

            var autoWorkshop = _config.AutoSyncServerOnWorkshop;
            if (ImGui.Checkbox("Auto-sync Submarines & stock when entering Workshop", ref autoWorkshop))
            {
                _config.AutoSyncServerOnWorkshop = autoWorkshop;
                changed = true;
            }

            ImGui.Spacing();
            ImGui.TextUnformatted($"Active FC Workspace Binding ({profile.FcInfo?.Name ?? profile.FcKey}):");
            var serverFcId = profile.ServerFcId;
            if (ImGui.InputText("Server FC ID / Slug (optional)", ref serverFcId, 64))
            {
                profile.ServerFcId = serverFcId;
                changed = true;
            }
            var fcUrlOverride = profile.ServerUrlOverride;
            if (ImGui.InputText("Per-FC Server URL Override (optional)", ref fcUrlOverride, 512))
            {
                profile.ServerUrlOverride = fcUrlOverride;
                changed = true;
            }
            var fcWorkshop = profile.EnableWorkshopTracking;
            if (ImGui.Checkbox("Track Workshop for this FC", ref fcWorkshop))
            {
                profile.EnableWorkshopTracking = fcWorkshop;
                changed = true;
            }

            var (effUrl, effKey, effFcId, effGameId) = _config.ResolveServerSettings(profile);
            ImGui.BeginDisabled(_syncBusy || string.IsNullOrWhiteSpace(effUrl));
            if (ImGui.Button("Test Server Connection"))
            {
                RunAsyncSync(async () =>
                {
                    var health = await _serverClient.CheckHealthAsync(effUrl).ConfigureAwait(false);
                    if (!health.Success || string.IsNullOrWhiteSpace(effKey))
                        return health;
                    var (ovRes, _) = await _serverClient.FetchOverviewAsync(effUrl, effKey, fcId: effFcId, fcGameId: effGameId).ConfigureAwait(false);
                    return ovRes;
                });
            }
            ImGui.SameLine();
            if (ImGui.Button("Refresh Categories from Server"))
            {
                RunAsyncSync(async () =>
                {
                    var (res, cats) = await _serverClient.FetchCategoriesAsync(effUrl, effKey, fcId: effFcId, fcGameId: effGameId).ConfigureAwait(false);
                    if (res.Success && cats.Count > 0)
                    {
                        var inc = cats.Where(static c => string.Equals(c.Kind, "income", StringComparison.OrdinalIgnoreCase)).Select(static c => c.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                        var exp = cats.Where(static c => string.Equals(c.Kind, "expense", StringComparison.OrdinalIgnoreCase)).Select(static c => c.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                        if (inc.Count > 0) _config.CustomIncomeCategories = inc;
                        if (exp.Count > 0) _config.CustomExpenseCategories = exp;
                        _pluginInterface.SavePluginConfig(_config);
                    }
                    return res;
                });
            }
            ImGui.EndDisabled();
        }
        else
        {
            ImGui.Separator();
            ImGui.TextUnformatted("Standalone Categories:");
            var kindNames = new[] { "Income", "Expense" };
            ImGui.SetNextItemWidth(100f);
            ImGui.Combo("Cat Type", ref _newCategoryKindIdx, kindNames, kindNames.Length);
            ImGui.SameLine();
            ImGui.SetNextItemWidth(200f);
            ImGui.InputText("New Category", ref _newCategoryText, 60);
            ImGui.SameLine();
            if (ImGui.Button("Add Category") && !string.IsNullOrWhiteSpace(_newCategoryText))
            {
                var list = _newCategoryKindIdx == 0 ? _config.CustomIncomeCategories : _config.CustomExpenseCategories;
                var name = _newCategoryText.Trim();
                if (!list.Any(c => string.Equals(c, name, StringComparison.OrdinalIgnoreCase)))
                {
                    list.Add(name);
                    changed = true;
                }
                _newCategoryText = string.Empty;
            }
            ImGui.TextDisabled($"Income: {string.Join(", ", _config.CustomIncomeCategories)}");
            ImGui.TextDisabled($"Expense: {string.Join(", ", _config.CustomExpenseCategories)}");
        }

        ImGui.Separator();
        ImGui.TextUnformatted("Data Backup / Server Migration:");
        if (ImGui.Button("Export Local Backup JSON"))
            ExportLocalBackupJson();
        ImGui.SameLine();
        if (ImGui.Button("Export Local CSV"))
            ExportLocalCsv();

        if (changed)
            _pluginInterface.SavePluginConfig(_config);
    }

    private void ExportLocalBackupJson()
    {
        var json = SelectedStore.ExportBackupJson();
        var suffix = FcProfileKey.FileSafeSuffix(EffectiveFcKey);
        var filename = string.IsNullOrEmpty(suffix) ? "companyledger-backup.json" : $"companyledger-backup-{suffix}.json";
        var exportPath = Path.Combine(_pluginInterface.ConfigDirectory.FullName, filename);
        Directory.CreateDirectory(_pluginInterface.ConfigDirectory.FullName);
        File.WriteAllText(exportPath, json, System.Text.Encoding.UTF8);
        ImGui.SetClipboardText(json);
        SetStatus($"Exported backup JSON to {exportPath} & clipboard (import via Server Web UI).", false);
    }

    private void ExportLocalCsv()
    {
        var csv = SelectedStore.ExportTransactionsCsv();
        var suffix = FcProfileKey.FileSafeSuffix(EffectiveFcKey);
        var filename = string.IsNullOrEmpty(suffix) ? "companyledger-export.csv" : $"companyledger-export-{suffix}.csv";
        var exportPath = Path.Combine(_pluginInterface.ConfigDirectory.FullName, filename);
        Directory.CreateDirectory(_pluginInterface.ConfigDirectory.FullName);
        File.WriteAllText(exportPath, csv, System.Text.Encoding.UTF8);
        ImGui.SetClipboardText(csv);
        SetStatus($"Exported CSV to {exportPath} & clipboard.", false);
    }

    private void RecordLocalAudit(ChestSnapshot chest)
    {
        var rec = SelectedStore.RecordAudit(
            chest.Gil,
            _tracker.CurrentCharacterName,
            _auditNotes);
        SetStatus($"Local audit saved ({rec.Status}). Variance: {rec.VarianceGil:+#,##0;-#,##0;0} Gil.", false);
    }

    private void SendAuditToServer(ChestSnapshot chest)
    {
        var profile = SelectedProfile;
        var (url, key, fcId, fcGameId) = _config.ResolveServerSettings(profile);
        var req = new ServerAuditRequest(
            ActualGil: chest.Gil,
            AuditedBy: _tracker.CurrentCharacterName,
            AuditDate: DateTimeOffset.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Notes: _auditNotes.Trim());
        RunAsyncSync(async () =>
        {
            var (res, _) = await _serverClient.PostAuditAsync(url, key, req, fcId: fcId, fcGameId: fcGameId).ConfigureAwait(false);
            return res;
        });
    }

    private void SendSubmarinesToServer()
    {
        var profile = SelectedProfile;
        var (url, key, fcId, fcGameId) = _config.ResolveServerSettings(profile);
        var req = TrackerService.BuildSubmarineSyncRequest(
            profile.CachedSubmarines,
            profile.LastChest,
            _tracker.CurrentCharacterName,
            DateTimeOffset.UtcNow);
        RunAsyncSync(() => _serverClient.SyncSubmarinesAsync(url, key, req, fcId: fcId, fcGameId: fcGameId));
    }

    private void SetStatus(string message, bool isError)
    {
        _statusMessage = message;
        _statusIsError = isError;
    }

    private void RunAsyncSync(Func<Task<SyncResult>> work)
    {
        _syncBusy = true;
        _statusIsError = false;
        _statusMessage = "Syncing...";

        _ = Task.Run(async () =>
        {
            try
            {
                var res = await work().ConfigureAwait(false);
                _statusIsError = !res.Success;
                _statusMessage = res.Message;
            }
            catch (Exception ex)
            {
                _statusIsError = true;
                _statusMessage = ex.Message;
            }
            finally
            {
                _syncBusy = false;
            }
        });
    }

    private void OpenExternalUrl(string url)
    {
        try
        {
            Util.OpenLink(url);
        }
        catch (Exception ex)
        {
            _statusIsError = true;
            _statusMessage = $"Could not open URL: {ex.Message}";
        }
    }
}
