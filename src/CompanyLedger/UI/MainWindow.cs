using CompanyLedger.Game;

namespace CompanyLedger.UI;

public sealed class MainWindow : Window
{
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

    public MainWindow(
        IDalamudPluginInterface pluginInterface,
        Configuration config,
        TrackerService tracker,
        SyncClient syncClient)
        : base("CompanyLedger — FC Finance & Submersibles###CompanyLedgerMain")
    {
        _pluginInterface = pluginInterface;
        _config = config;
        _tracker = tracker;
        _syncClient = syncClient;

        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(680, 460),
            MaximumSize = new Vector2(1400, 1000),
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
        var fcLabel = fc is not null
            ? $"{fc.Name} (Rank {fc.Rank} · {fc.OnlineMembers}/{fc.TotalMembers} online)"
            : "Free Company info unavailable (open FC window or zone in)";

        ImGui.TextUnformatted(fcLabel);
        ImGui.SameLine();
        if (ImGui.SmallButton("Refresh"))
            _tracker.RefreshNow();

        if (!string.IsNullOrWhiteSpace(_config.SheetUrl))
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
        if (ImGui.Button("Sync Audit to Google Sheet"))
            SendAuditToAppsScript(chest!);
        ImGui.SameLine();
        if (ImGui.Button("Post Chest Snapshot to Discord"))
            SendAuditToDiscord(chest!);
        ImGui.EndDisabled();

        ImGui.SameLine();
        if (ImGui.Button("Open Pre-filled Audit Note in Form") && chest is not null)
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
                if (ImGui.SmallButton($"Pre-fill Form##{i}"))
                {
                    var absAmount = Math.Abs(d.Delta);
                    var kind = d.Delta >= 0 ? TransactionKind.Income : TransactionKind.Expense;
                    var cat = d.Delta >= 0 ? "Market Board / Crafting" : "Consumables Buying";
                    var url = FormUrlBuilder.BuildPrefilledUrl(
                        _config.FormBaseUrl,
                        _config.FormFields,
                        new FinanceTransactionDraft(
                            Kind: kind,
                            MemberName: _tracker.CurrentCharacterName,
                            Category: cat,
                            DateIso: d.TimestampUtc.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                            AmountGil: absAmount,
                            Details: $"Observed Chest delta ({d.Delta:+#,##0;-#,##0;0} Gil)"));
                    OpenExternalUrl(url);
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
        if (ImGui.Button("Sync Fleet & Stock to Sheet"))
            SendSubmarinesToAppsScript();
        ImGui.SameLine();
        if (ImGui.Button("Post Fleet to Discord"))
            SendFleetToDiscord();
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
            if (ImGui.Button("Log Salvage Income in Google Form"))
            {
                var url = FormUrlBuilder.BuildPrefilledUrl(
                    _config.FormBaseUrl,
                    _config.FormFields,
                    new FinanceTransactionDraft(
                        Kind: TransactionKind.Income,
                        MemberName: _tracker.CurrentCharacterName,
                        Category: "Submarine / Workshop",
                        DateIso: DateTimeOffset.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        AmountGil: totalSalvage,
                        Details: $"Submersible salvaged accessories ({subs.Count} subs)"));
                OpenExternalUrl(url);
            }
        }
    }

    private void DrawQuickLogTab()
    {
        var kinds = Enum.GetNames<TransactionKind>();
        ImGui.Combo("Transaction Type", ref _txKindIndex, kinds, kinds.Length);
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
        if (ImGui.Button("Open Pre-filled Google Form"))
            OpenExternalUrl(FormUrlBuilder.BuildPrefilledUrl(_config.FormBaseUrl, _config.FormFields, draft));

        ImGui.SameLine();
        ImGui.BeginDisabled(_syncBusy || !parsedOk || string.IsNullOrWhiteSpace(_config.AppsScriptWebAppUrl));
        if (ImGui.Button("Submit via Apps Script"))
            SendTransactionToAppsScript(draft);
        ImGui.EndDisabled();

        if (!parsedOk)
            ImGui.TextDisabled("Enter a positive integer Gil amount (for example: 450000).");
    }

    private void DrawSettingsTab()
    {
        var changed = false;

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

        var member = _config.DefaultMemberName;
        if (ImGui.InputText("Default Auditor / Member Name", ref member, 128))
        {
            _config.DefaultMemberName = member;
            changed = true;
        }

        ImGui.Separator();
        ImGui.TextUnformatted("Discord Webhook Alerts:");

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

        ImGui.Separator();
        ImGui.TextUnformatted("Optional One-Click Sheet Sync (Google Apps Script Web App):");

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

        if (changed)
            _pluginInterface.SavePluginConfig(_config);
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
