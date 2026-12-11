using CompanyLedger.Game;

namespace CompanyLedger.UI;

public sealed class MainWindow : Window
{
    private static readonly string[] TransactionKindNames = Enum.GetNames<TransactionKind>();

    private static readonly string[] SyncModeLabels =
    [
        "Standalone (PC Local)",
        "CompanyLedger-Server (Shared)",
        "Google Sheets (Temporary)",
    ];

    private static readonly string[] IncomeCategories =
    [
        "Submarine / Workshop",
        "Market Board / Crafting",
        "Others",
    ];

    private static readonly string[] ExpenseCategories =
    [
        "Submarine / Workshop",
        "Housing",
        "Consumables Buying",
        "Member Continuing Fund",
        "Others",
    ];

    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly Configuration _config;
    private readonly TrackerService _tracker;
    private readonly SyncClient _syncClient;
    private readonly ServerSyncClient _serverClient;
    private readonly LocalLedgerStore _localStore;

    private string _auditNotes = string.Empty;
    private string _statusMessage = string.Empty;
    private bool _statusIsError;
    private bool _syncBusy;

    // Quick Log form state
    private int _txKindIndex = 1; // Income by default
    private int _incomeCategoryIdx;
    private int _expenseCategoryIdx = 2; // Consumables Buying
    private string _logMember = string.Empty;
    private string _logAmountText = string.Empty;
    private int _logNoInterestDays = 14;
    private string _logDate = DateTimeOffset.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private string _logDetails = string.Empty;

    // Cached local history views refreshed only when LocalLedgerStore.Revision changes.
    private long _cachedLocalRevision = -1;
    private LocalOverviewStats? _cachedOverview;
    private LocalFleetStats? _cachedFleetStats;
    private IReadOnlyList<LocalTransactionRecord> _cachedLocalTxs = [];
    private IReadOnlyList<LocalAuditRecord> _cachedLocalAudits = [];
    private IReadOnlyList<LocalVoyageRecord> _cachedLocalVoyages = [];

    public MainWindow(
        IDalamudPluginInterface pluginInterface,
        Configuration config,
        TrackerService tracker,
        SyncClient syncClient,
        ServerSyncClient serverClient,
        LocalLedgerStore localStore)
        : base("CompanyLedger — FC Finance & Submersibles###CompanyLedgerMain")
    {
        _pluginInterface = pluginInterface;
        _config = config;
        _tracker = tracker;
        _syncClient = syncClient;
        _serverClient = serverClient;
        _localStore = localStore;

        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(720, 480),
            MaximumSize = new Vector2(1440, 1020),
        };
    }

    public override void Draw()
    {
        DrawHeaderBar();
        ImGui.Separator();

        if (ImGui.BeginTabBar("##CompanyLedgerTabs"))
        {
            if (ImGui.BeginTabItem("Dashboard"))
            {
                DrawDashboardTab();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Submarines"))
            {
                DrawSubmarinesTab();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Quick Log"))
            {
                DrawQuickLogTab();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("History"))
            {
                DrawHistoryTab();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Settings"))
            {
                DrawSettingsTab();
                ImGui.EndTabItem();
            }

            ImGui.EndTabBar();
        }
    }

    private void DrawHeaderBar()
    {
        var fc = _config.LastFcInfo;
        var modeTag = SyncModeLabels[(int)_config.SyncMode];
        var fcLabel = fc is not null
            ? $"{fc.Name} (Rank {fc.Rank} · {fc.OnlineMembers}/{fc.TotalMembers} online) · [{modeTag}]"
            : $"Free Company info unavailable · [{modeTag}]";

        ImGui.TextUnformatted(fcLabel);
        ImGui.SameLine();
        if (ImGui.SmallButton("Refresh"))
            _tracker.RefreshNow();

        if (_config.SyncMode == StorageMode.SelfHostedServer && !string.IsNullOrWhiteSpace(_config.ServerUrl))
        {
            ImGui.SameLine();
            if (ImGui.SmallButton("Open Web UI"))
                OpenExternalUrl(_config.ServerUrl.Trim().TrimEnd('/'));
        }
        else if (_config.SyncMode == StorageMode.GoogleSheetsTemporary && !string.IsNullOrWhiteSpace(_config.SheetUrl))
        {
            ImGui.SameLine();
            if (ImGui.SmallButton("Open Google Sheet"))
                OpenExternalUrl(_config.SheetUrl);
        }

        if (!string.IsNullOrEmpty(_statusMessage))
        {
            var color = _statusIsError
                ? new Vector4(1f, 0.42f, 0.42f, 1f)
                : new Vector4(0.42f, 0.92f, 0.56f, 1f);
            ImGui.TextColored(color, _statusMessage);
        }
    }

    private void DrawDashboardTab()
    {
        var chest = _config.LastChest;
        var gilText = chest is not null ? $"{chest.Gil:N0} Gil" : "Open Company Chest once to load";
        var loadedBadge = _tracker.IsChestGilLoadedNow ? "LIVE" : "CACHED";

        ImGui.TextUnformatted($"Company Chest Gil [{loadedBadge}]: {gilText}");
        if (chest is not null)
        {
            ImGui.SameLine();
            if (ImGui.SmallButton("Copy Gil"))
                ImGui.SetClipboardText(chest.Gil.ToString(CultureInfo.InvariantCulture));

            ImGui.TextUnformatted(
                $"MRM Stock: {chest.TotalMrm:N0} (Chest {chest.ChestMrmCount:N0} + Bag {chest.BagMrmCount:N0}) " +
                $"→ {chest.FullRepairCyclesLeft} full repair cycle(s)");
            ImGui.TextUnformatted(
                $"Ceruleum Tanks: {chest.TotalCeruleum:N0} (Chest {chest.ChestCeruleumCount:N0} + Bag {chest.BagCeruleumCount:N0})");
        }

        ImGui.Spacing();
        ImGui.SetNextItemWidth(340f);
        ImGui.InputText("Audit Notes", ref _auditNotes, 200);

        ImGui.BeginDisabled(_syncBusy || chest is null);
        if (_config.SyncMode == StorageMode.SelfHostedServer)
        {
            if (ImGui.Button("Sync Audit to Server"))
                SendAuditToServer(chest!);
            ImGui.SameLine();
            if (ImGui.Button("Record Local Audit"))
                RecordLocalAudit(chest!);
        }
        else if (_config.SyncMode == StorageMode.GoogleSheetsTemporary)
        {
            if (ImGui.Button("Sync Audit to Google Sheet"))
                SendAuditToAppsScript(chest!);
            ImGui.SameLine();
            if (ImGui.Button("Record Local Audit"))
                RecordLocalAudit(chest!);
        }
        else
        {
            if (ImGui.Button("Record Local Audit"))
                RecordLocalAudit(chest!);
        }

        if (!string.IsNullOrWhiteSpace(_config.DiscordWebhookUrl))
        {
            ImGui.SameLine();
            if (ImGui.Button("Post Chest Snapshot to Discord"))
                SendAuditToDiscord(chest!);
        }
        ImGui.EndDisabled();

        if (_config.SyncMode == StorageMode.GoogleSheetsTemporary && chest is not null)
        {
            ImGui.SameLine();
            if (ImGui.Button("Open Pre-filled Audit Note in Form"))
            {
                var draft = new FinanceTransactionDraft(
                    Kind: TransactionKind.Income,
                    MemberName: _tracker.CurrentCharacterName,
                    Category: "Others",
                    DateIso: DateTimeOffset.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    AmountGil: 0,
                    Details: $"In-game Chest Gil check: {chest.Gil:N0}");
                OpenExternalUrl(FormUrlBuilder.BuildPrefilledUrl(_config.FormBaseUrl, _config.FormFields, draft));
            }
        }

        ImGui.Separator();
        ImGui.TextUnformatted("Session & Recent Company Chest Gil Deltas:");

        var deltas = _config.RecentGilDeltas;
        if (deltas.Count == 0)
        {
            ImGui.TextDisabled("No Gil changes observed yet.");
            return;
        }

        if (ImGui.BeginTable("##DeltasTable", 4, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY, new Vector2(-1, -1)))
        {
            ImGui.TableSetupColumn("Time (Local)");
            ImGui.TableSetupColumn("Delta");
            ImGui.TableSetupColumn("New Chest Balance");
            ImGui.TableSetupColumn("Action");
            ImGui.TableHeadersRow();

            for (var i = 0; i < deltas.Count; i++)
            {
                var d = deltas[i];
                ImGui.TableNextRow();
                ImGui.TableSetColumnIndex(0);
                ImGui.TextUnformatted(d.TimestampUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));

                ImGui.TableSetColumnIndex(1);
                var col = d.Delta >= 0
                    ? new Vector4(0.35f, 0.90f, 0.45f, 1f)
                    : new Vector4(0.95f, 0.40f, 0.40f, 1f);
                ImGui.TextColored(col, $"{d.Delta:+#,##0;-#,##0;0} Gil");

                ImGui.TableSetColumnIndex(2);
                ImGui.TextUnformatted($"{d.NewGil:N0} Gil");

                ImGui.TableSetColumnIndex(3);
                var absAmount = Math.Abs(d.Delta);
                var kind = d.Delta >= 0 ? TransactionKind.Income : TransactionKind.Expense;
                var cat = d.Delta >= 0 ? "Market Board / Crafting" : "Consumables Buying";
                var dateIso = d.TimestampUtc.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var details = $"Observed Chest delta ({d.Delta:+#,##0;-#,##0;0} Gil)";

                if (_config.SyncMode == StorageMode.SelfHostedServer)
                {
                    if (ImGui.SmallButton($"Sync to Server##{i}"))
                        SendDeltaToServer(d);
                }
                else if (_config.SyncMode == StorageMode.GoogleSheetsTemporary)
                {
                    if (ImGui.SmallButton($"Pre-fill Form##{i}"))
                    {
                        var url = FormUrlBuilder.BuildPrefilledUrl(
                            _config.FormBaseUrl,
                            _config.FormFields,
                            new FinanceTransactionDraft(kind, _tracker.CurrentCharacterName, cat, dateIso, absAmount, Details: details));
                        OpenExternalUrl(url);
                    }
                }
                else
                {
                    if (ImGui.SmallButton($"Save Local##{i}"))
                    {
                        _localStore.AddTransaction(
                            new FinanceTransactionDraft(kind, _tracker.CurrentCharacterName, cat, dateIso, absAmount, Details: details));
                        SetStatus($"Saved local {kind} ({absAmount:N0} Gil).", false);
                    }
                }
            }
            ImGui.EndTable();
        }
    }

    private void DrawSubmarinesTab()
    {
        var subs = _config.CachedSubmarines;
        var workshopBadge = _tracker.IsInWorkshopNow ? "LIVE IN WORKSHOP" : "CACHED";
        ImGui.TextUnformatted($"Submersible Fleet [{workshopBadge}]");

        ImGui.SameLine();
        ImGui.BeginDisabled(_syncBusy || subs.Count == 0);
        if (_config.SyncMode == StorageMode.SelfHostedServer)
        {
            if (ImGui.Button("Sync Fleet & Voyages to Server"))
                SendSubmarinesToServer();
        }
        else if (_config.SyncMode == StorageMode.GoogleSheetsTemporary)
        {
            if (ImGui.Button("Sync Fleet & Stock to Sheet"))
                SendSubmarinesToAppsScript();
        }
        else
        {
            if (ImGui.Button("Save Voyages Locally"))
            {
                var added = _localStore.RecordSubmarineVoyages(subs);
                SetStatus($"Recorded {added} new voyage(s) in local history.", false);
            }
        }

        if (!string.IsNullOrWhiteSpace(_config.DiscordWebhookUrl))
        {
            ImGui.SameLine();
            if (ImGui.Button("Post Fleet to Discord"))
                SendFleetToDiscord();
        }
        ImGui.EndDisabled();

        if (subs.Count == 0)
        {
            ImGui.Spacing();
            ImGui.TextDisabled("Enter your FC Company Workshop to read your 4 Submersibles automatically.");
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var totalSalvage = subs.Sum(static s => s.SalvagedAccessoriesGil);

        ImGui.Spacing();
        if (ImGui.BeginTable("##SubTable", 7, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg))
        {
            ImGui.TableSetupColumn("Slot");
            ImGui.TableSetupColumn("Name");
            ImGui.TableSetupColumn("Rank");
            ImGui.TableSetupColumn("Build");
            ImGui.TableSetupColumn("Route");
            ImGui.TableSetupColumn("Status / Timer");
            ImGui.TableSetupColumn("Last Salvage");
            ImGui.TableHeadersRow();

            foreach (var sub in subs)
            {
                var (ready, statusText) = SubmarineFormatter.FormatReturnStatus(sub.ReturnTimeUnix, now);
                ImGui.TableNextRow();

                ImGui.TableSetColumnIndex(0);
                ImGui.TextUnformatted($"Sub {sub.SlotIndex}");

                ImGui.TableSetColumnIndex(1);
                ImGui.TextUnformatted(sub.Name);

                ImGui.TableSetColumnIndex(2);
                ImGui.TextUnformatted(sub.Rank.ToString(CultureInfo.InvariantCulture));

                ImGui.TableSetColumnIndex(3);
                ImGui.TextUnformatted(sub.BuildCode);

                ImGui.TableSetColumnIndex(4);
                ImGui.TextUnformatted(sub.RouteCode);

                ImGui.TableSetColumnIndex(5);
                if (ready)
                    ImGui.TextColored(new Vector4(0.35f, 0.90f, 0.45f, 1f), statusText);
                else
                    ImGui.TextUnformatted(statusText);

                ImGui.TableSetColumnIndex(6);
                ImGui.TextUnformatted(sub.SalvagedAccessoriesGil > 0
                    ? $"{sub.SalvagedAccessoriesGil:N0} Gil"
                    : "-");
            }

            ImGui.EndTable();
        }

        ImGui.Spacing();
        ImGui.TextUnformatted($"Total Last-Voyage Salvaged Accessories Value: {totalSalvage:N0} Gil");
        if (totalSalvage > 0)
        {
            ImGui.SameLine();
            var draft = new FinanceTransactionDraft(
                Kind: TransactionKind.Income,
                MemberName: _tracker.CurrentCharacterName,
                Category: "Submarine / Workshop",
                DateIso: DateTimeOffset.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                AmountGil: totalSalvage,
                Details: $"Submersible salvaged accessories ({subs.Count} subs)");

            if (_config.SyncMode == StorageMode.SelfHostedServer)
            {
                if (ImGui.Button("Log Salvage Income to Server"))
                    SendTransactionToServer(draft);
            }
            else if (_config.SyncMode == StorageMode.GoogleSheetsTemporary)
            {
                if (ImGui.Button("Log Salvage Income in Google Form"))
                    OpenExternalUrl(FormUrlBuilder.BuildPrefilledUrl(_config.FormBaseUrl, _config.FormFields, draft));
            }
            else
            {
                if (ImGui.Button("Log Salvage Income Locally"))
                {
                    _localStore.AddTransaction(draft);
                    SetStatus($"Logged local salvage income ({totalSalvage:N0} Gil).", false);
                }
            }
        }
    }

    private void DrawQuickLogTab()
    {
        ImGui.Combo("Transaction Type", ref _txKindIndex, TransactionKindNames, TransactionKindNames.Length);
        var kind = (TransactionKind)_txKindIndex;

        if (kind is TransactionKind.Deposit or TransactionKind.Loan or TransactionKind.Repayment)
        {
            if (string.IsNullOrEmpty(_logMember))
                _logMember = _tracker.CurrentCharacterName;
            ImGui.InputText("Member Name", ref _logMember, 128);
        }
        else if (kind == TransactionKind.Income)
        {
            ImGui.Combo("Income Category", ref _incomeCategoryIdx, IncomeCategories, IncomeCategories.Length);
        }
        else if (kind == TransactionKind.Expense)
        {
            ImGui.Combo("Expense Category", ref _expenseCategoryIdx, ExpenseCategories, ExpenseCategories.Length);
        }

        if (kind == TransactionKind.Loan)
            ImGui.InputInt("No-Interest Days", ref _logNoInterestDays);

        ImGui.InputText("Date (YYYY-MM-DD)", ref _logDate, 32);
        ImGui.InputText("Amount (Gil)", ref _logAmountText, 32);
        ImGui.InputText("Details / Notes", ref _logDetails, 256);

        var parsedOk = long.TryParse(_logAmountText.Replace(",", "").Trim(), out var amount) && amount > 0;
        var category = kind switch
        {
            TransactionKind.Income => IncomeCategories[_incomeCategoryIdx],
            TransactionKind.Expense => ExpenseCategories[_expenseCategoryIdx],
            _ => string.Empty,
        };
        var draft = new FinanceTransactionDraft(
            Kind: kind,
            MemberName: string.IsNullOrWhiteSpace(_logMember) ? _tracker.CurrentCharacterName : _logMember.Trim(),
            Category: category,
            DateIso: _logDate,
            AmountGil: parsedOk ? amount : 0,
            NoInterestDays: Math.Max(0, _logNoInterestDays),
            Details: _logDetails);

        ImGui.Spacing();
        if (_config.SyncMode == StorageMode.SelfHostedServer)
        {
            ImGui.BeginDisabled(_syncBusy || !parsedOk || string.IsNullOrWhiteSpace(_config.ServerUrl));
            if (ImGui.Button("Submit to Server"))
                SendTransactionToServer(draft);
            ImGui.EndDisabled();
            ImGui.SameLine();
        }

        ImGui.BeginDisabled(!parsedOk);
        if (ImGui.Button("Save Locally"))
        {
            _localStore.AddTransaction(draft);
            SetStatus($"Saved local {draft.Kind} ({draft.AmountGil:N0} Gil).", false);
            _logAmountText = string.Empty;
            _logDetails = string.Empty;
        }
        ImGui.EndDisabled();

        if (_config.SyncMode == StorageMode.GoogleSheetsTemporary)
        {
            ImGui.SameLine();
            if (ImGui.Button("Open Pre-filled Google Form"))
                OpenExternalUrl(FormUrlBuilder.BuildPrefilledUrl(_config.FormBaseUrl, _config.FormFields, draft));

            ImGui.SameLine();
            ImGui.BeginDisabled(_syncBusy || !parsedOk || string.IsNullOrWhiteSpace(_config.AppsScriptWebAppUrl));
            if (ImGui.Button("Submit via Apps Script"))
                SendTransactionToAppsScript(draft);
            ImGui.EndDisabled();
        }

        if (!parsedOk)
            ImGui.TextDisabled("Enter a positive integer Gil amount (for example: 450000).");
    }

    private void EnsureLocalHistoryCache()
    {
        var rev = _localStore.Revision;
        if (rev == _cachedLocalRevision && _cachedOverview is not null && _cachedFleetStats is not null)
            return;

        _cachedOverview = _localStore.ComputeOverview();
        _cachedFleetStats = _localStore.ComputeFleetStats();
        _cachedLocalTxs = _localStore.GetTransactions();
        _cachedLocalAudits = _localStore.GetAudits();
        _cachedLocalVoyages = _localStore.GetVoyages();
        _cachedLocalRevision = rev;
    }

    private void DrawHistoryTab()
    {
        EnsureLocalHistoryCache();
        var overview = _cachedOverview!;
        var fleetStats = _cachedFleetStats!;

        ImGui.TextUnformatted(
            $"Local Ledger ({overview.TotalRecords} entries): Chest Balance {overview.ChestBalanceGil:N0} Gil | " +
            $"Deposits {overview.MemberDepositsGil:N0} | Operating Net {overview.NetOperatingGil:+#,##0;-#,##0;0} | " +
            $"Sub Net {overview.SubNetGil:+#,##0;-#,##0;0}");
        ImGui.TextUnformatted(
            $"Recorded Voyages: {fleetStats.TotalVoyages} | Total Salvage: {fleetStats.TotalSalvagedAccessoriesGil:N0} Gil | " +
            $"Avg / Voyage: {fleetStats.AverageSalvagePerVoyage:N0} Gil");

        ImGui.SameLine();
        if (ImGui.SmallButton("Copy CSV"))
        {
            ImGui.SetClipboardText(_localStore.ExportTransactionsCsv());
            SetStatus("Copied local ledger CSV to clipboard.", false);
        }

        ImGui.Separator();

        if (ImGui.BeginTabBar("##HistorySubTabs"))
        {
            if (ImGui.BeginTabItem("Transactions"))
            {
                DrawLocalTransactionsTable();
                ImGui.EndTabItem();
            }
            if (ImGui.BeginTabItem("Audits"))
            {
                DrawLocalAuditsTable();
                ImGui.EndTabItem();
            }
            if (ImGui.BeginTabItem("Voyages & Routes"))
            {
                DrawLocalVoyagesTable(fleetStats);
                ImGui.EndTabItem();
            }
            ImGui.EndTabBar();
        }
    }

    private void DrawLocalTransactionsTable()
    {
        var txs = _cachedLocalTxs;
        if (txs.Count == 0)
        {
            ImGui.TextDisabled("No local transactions recorded yet. Use Quick Log to add entries.");
            return;
        }

        if (ImGui.BeginTable("##LocalTxTable", 6, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY, new Vector2(-1, -1)))
        {
            ImGui.TableSetupColumn("Date");
            ImGui.TableSetupColumn("Type");
            ImGui.TableSetupColumn("Category / Member");
            ImGui.TableSetupColumn("Flow");
            ImGui.TableSetupColumn("Details");
            ImGui.TableSetupColumn("Action");
            ImGui.TableHeadersRow();

            for (var i = 0; i < txs.Count; i++)
            {
                var t = txs[i];
                ImGui.TableNextRow();
                ImGui.TableSetColumnIndex(0);
                ImGui.TextUnformatted(t.TxDate);

                ImGui.TableSetColumnIndex(1);
                ImGui.TextUnformatted(t.Kind.ToString());

                ImGui.TableSetColumnIndex(2);
                ImGui.TextUnformatted(string.IsNullOrEmpty(t.MemberName) ? t.Category : t.MemberName);

                ImGui.TableSetColumnIndex(3);
                var col = t.ChestFlowGil >= 0
                    ? new Vector4(0.35f, 0.90f, 0.45f, 1f)
                    : new Vector4(0.95f, 0.40f, 0.40f, 1f);
                ImGui.TextColored(col, $"{t.ChestFlowGil:+#,##0;-#,##0;0} Gil");

                ImGui.TableSetColumnIndex(4);
                ImGui.TextUnformatted(t.Details);

                ImGui.TableSetColumnIndex(5);
                if (ImGui.SmallButton($"Delete##tx{t.Id}"))
                {
                    _localStore.DeleteTransaction(t.Id);
                    SetStatus("Deleted local transaction.", false);
                }
            }
            ImGui.EndTable();
        }
    }

    private void DrawLocalAuditsTable()
    {
        var audits = _cachedLocalAudits;
        if (audits.Count == 0)
        {
            ImGui.TextDisabled("No local chest audits recorded yet.");
            return;
        }

        if (ImGui.BeginTable("##LocalAuditsTable", 6, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY, new Vector2(-1, -1)))
        {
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

        if (ImGui.BeginTable("##LocalVoyagesTable", 5, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY, new Vector2(-1, -1)))
        {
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
    }

    private void DrawSettingsTab()
    {
        var changed = false;

        var modeIdx = (int)_config.SyncMode;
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

        if (_config.SyncMode == StorageMode.SelfHostedServer)
        {
            ImGui.Separator();
            ImGui.TextUnformatted("CompanyLedger-Server Settings:");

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

            ImGui.BeginDisabled(_syncBusy || string.IsNullOrWhiteSpace(_config.ServerUrl));
            if (ImGui.Button("Test Server Connection"))
            {
                RunAsyncSync(async () =>
                {
                    var health = await _serverClient.CheckHealthAsync(_config.ServerUrl).ConfigureAwait(false);
                    if (!health.Success || string.IsNullOrWhiteSpace(_config.ServerApiKey))
                        return health;
                    var (ovRes, _) = await _serverClient.FetchOverviewAsync(_config.ServerUrl, _config.ServerApiKey).ConfigureAwait(false);
                    return ovRes;
                });
            }
            ImGui.EndDisabled();
        }
        else if (_config.SyncMode == StorageMode.GoogleSheetsTemporary)
        {
            ImGui.Separator();
            ImGui.TextUnformatted("Temporary Google Sheets & Forms Settings:");

            var sheetUrl = _config.SheetUrl;
            if (ImGui.InputText("Google Sheet URL", ref sheetUrl, 512))
            {
                _config.SheetUrl = sheetUrl;
                changed = true;
            }

            var formUrl = _config.FormBaseUrl;
            if (ImGui.InputText("Google Form View URL", ref formUrl, 512))
            {
                _config.FormBaseUrl = formUrl;
                changed = true;
            }

            if (ImGui.SmallButton("Load Astrovalian Form Preset"))
            {
                _config.FormBaseUrl = FormUrlBuilder.DefaultAstrovalianFormUrl;
                _config.FormFields = FormFieldMapping.AstrovalianDefaults();
                changed = true;
            }

            var scriptUrl = _config.AppsScriptWebAppUrl;
            if (ImGui.InputText("Apps Script Web App URL", ref scriptUrl, 512))
            {
                _config.AppsScriptWebAppUrl = scriptUrl;
                changed = true;
            }

            var token = _config.AppsScriptToken;
            if (ImGui.InputText("Apps Script Sync Token", ref token, 256, ImGuiInputTextFlags.Password))
            {
                _config.AppsScriptToken = token;
                changed = true;
            }

            ImGui.BeginDisabled(_syncBusy || string.IsNullOrWhiteSpace(_config.AppsScriptWebAppUrl));
            if (ImGui.Button("Test Apps Script Connection"))
            {
                RunAsyncSync(() => _syncClient.PostAppsScriptAsync(
                    _config.AppsScriptWebAppUrl,
                    new { action = "ping", token = _config.AppsScriptToken }));
            }
            ImGui.EndDisabled();
        }

        ImGui.Separator();
        ImGui.TextUnformatted("Discord Webhook Alerts (optional, works in any mode):");

        var webhook = _config.DiscordWebhookUrl;
        if (ImGui.InputText("Discord Webhook URL", ref webhook, 512, ImGuiInputTextFlags.Password))
        {
            _config.DiscordWebhookUrl = webhook;
            changed = true;
        }

        var notifyDelta = _config.NotifyOnChestGilDelta;
        if (ImGui.Checkbox("Auto-notify Discord on Chest Gil change", ref notifyDelta))
        {
            _config.NotifyOnChestGilDelta = notifyDelta;
            changed = true;
        }

        var minDelta = (int)Math.Clamp(_config.MinGilDeltaToNotify, 0, int.MaxValue);
        ImGui.SetNextItemWidth(160f);
        if (ImGui.InputInt("Min Gil delta to alert", ref minDelta))
        {
            _config.MinGilDeltaToNotify = Math.Max(0, minDelta);
            changed = true;
        }

        var notifySubs = _config.NotifyOnSubmarineReturn;
        if (ImGui.Checkbox("Auto-notify Discord when a Submersible returns", ref notifySubs))
        {
            _config.NotifyOnSubmarineReturn = notifySubs;
            changed = true;
        }

        if (changed)
            _pluginInterface.SavePluginConfig(_config);
    }

    private void RecordLocalAudit(ChestSnapshot chest)
    {
        var rec = _localStore.RecordAudit(
            chest.Gil,
            _tracker.CurrentCharacterName,
            _auditNotes);
        SetStatus($"Local audit saved ({rec.Status}). Variance: {rec.VarianceGil:+#,##0;-#,##0;0} Gil.", false);
    }

    private void SendAuditToServer(ChestSnapshot chest)
    {
        var req = new ServerAuditRequest(
            ActualGil: chest.Gil,
            AuditedBy: _tracker.CurrentCharacterName,
            AuditDate: DateTimeOffset.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Notes: _auditNotes.Trim());
        RunAsyncSync(async () =>
        {
            var (res, _) = await _serverClient.PostAuditAsync(_config.ServerUrl, _config.ServerApiKey, req).ConfigureAwait(false);
            return res;
        });
    }

    private void SendDeltaToServer(GilDeltaRecord delta)
    {
        var req = new ServerDeltaRequest(
            ObservedAt: delta.TimestampUtc.ToString("O", CultureInfo.InvariantCulture),
            PreviousGil: delta.PreviousGil,
            NewGil: delta.NewGil,
            DeltaGil: delta.Delta,
            ObservedBy: _tracker.CurrentCharacterName,
            Note: delta.Note ?? string.Empty);
        RunAsyncSync(() => _serverClient.PostGilDeltaAsync(_config.ServerUrl, _config.ServerApiKey, req));
    }

    private void SendSubmarinesToServer()
    {
        var req = TrackerService.BuildSubmarineSyncRequest(
            _config.CachedSubmarines,
            _config.LastChest,
            _tracker.CurrentCharacterName,
            DateTimeOffset.UtcNow);
        RunAsyncSync(() => _serverClient.SyncSubmarinesAsync(_config.ServerUrl, _config.ServerApiKey, req));
    }

    private void SendTransactionToServer(FinanceTransactionDraft draft)
    {
        var kind = draft.Kind switch
        {
            TransactionKind.Deposit => "deposit",
            TransactionKind.Income => "income",
            TransactionKind.Expense => "expense",
            TransactionKind.Loan => "loan",
            TransactionKind.Repayment => "repayment",
            _ => "others",
        };
        var req = new ServerTransactionRequest(
            Kind: kind,
            Scope: string.Empty,
            Category: draft.Category,
            MemberName: draft.MemberName,
            AmountGil: draft.AmountGil,
            TxDate: draft.DateIso,
            NoInterestDays: draft.NoInterestDays,
            Details: draft.Details);
        RunAsyncSync(() => _serverClient.PostTransactionAsync(_config.ServerUrl, _config.ServerApiKey, req));
    }

    private void SendAuditToAppsScript(ChestSnapshot chest)
    {
        var payload = new AppsScriptAuditPayload(
            Action: "audit",
            Token: _config.AppsScriptToken,
            Date: DateTimeOffset.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            AuditedBy: _tracker.CurrentCharacterName,
            ActualGil: chest.Gil,
            Notes: _auditNotes.Trim());
        RunAsyncSync(() => _syncClient.PostAppsScriptAsync(_config.AppsScriptWebAppUrl, payload));
    }

    private void SendAuditToDiscord(ChestSnapshot chest)
    {
        var json = DiscordWebhookPayloadBuilder.BuildAuditWebhook(
            _config.LastFcInfo?.Name ?? string.Empty,
            chest,
            _tracker.CurrentCharacterName,
            _auditNotes);
        RunAsyncSync(() => _syncClient.PostDiscordWebhookAsync(_config.DiscordWebhookUrl, json));
    }

    private void SendSubmarinesToAppsScript()
    {
        var now = DateTimeOffset.UtcNow;
        var rows = _config.CachedSubmarines.Select(s =>
        {
            var (_, status) = SubmarineFormatter.FormatReturnStatus(s.ReturnTimeUnix, now);
            return new AppsScriptSubmarineRow(
                Slot: s.SlotIndex,
                Name: s.Name,
                Rank: s.Rank,
                Build: s.BuildCode,
                Route: s.RouteCode,
                Status: status,
                EstGilPerCycle: s.SalvagedAccessoriesGil > 0 ? s.SalvagedAccessoriesGil : null,
                Notes: $"R{s.Rank} · Salvage {s.SalvagedAccessoriesGil:N0}");
        }).ToList();

        var chest = _config.LastChest;
        var payload = new AppsScriptSubmarinesPayload(
            Action: "submarines",
            Token: _config.AppsScriptToken,
            Fleet: rows,
            MrmStock: chest?.TotalMrm ?? 0,
            CeruleumTanks: chest?.TotalCeruleum ?? 0,
            CheckedDate: DateTimeOffset.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            CheckedBy: _tracker.CurrentCharacterName);

        RunAsyncSync(() => _syncClient.PostAppsScriptAsync(_config.AppsScriptWebAppUrl, payload));
    }

    private void SendFleetToDiscord()
    {
        var json = DiscordWebhookPayloadBuilder.BuildFleetSummaryWebhook(
            _config.LastFcInfo?.Name ?? string.Empty,
            _config.CachedSubmarines,
            _config.LastChest,
            DateTimeOffset.UtcNow);
        RunAsyncSync(() => _syncClient.PostDiscordWebhookAsync(_config.DiscordWebhookUrl, json));
    }

    private void SendTransactionToAppsScript(FinanceTransactionDraft draft)
    {
        var payload = new AppsScriptTransactionPayload(
            Action: "transaction",
            Token: _config.AppsScriptToken,
            Kind: draft.Kind.ToString(),
            Member: draft.MemberName,
            Category: draft.Category,
            Date: draft.DateIso,
            Amount: draft.AmountGil,
            NoInterestDays: draft.NoInterestDays,
            Details: draft.Details);
        RunAsyncSync(() => _syncClient.PostAppsScriptAsync(_config.AppsScriptWebAppUrl, payload));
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
