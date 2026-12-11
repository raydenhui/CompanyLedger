# Architecture

This document describes CompanyLedger's file layout, runtime data flow, and dual-mode open-source
direction.

## File Map

```text
CompanyLedger/
├── src/
│   ├── CompanyLedger.Core/          # Pure .NET 10 logic (offline-testable, no Dalamud refs)
│   │   ├── ChestDeltaTracker.cs     # Session & persisted Gil delta history (bounded ring list)
│   │   ├── DiscordWebhookPayloadBuilder.cs # Embed JSON builders for audits, deltas, and fleet
│   │   ├── FormUrlBuilder.cs        # Pre-filled Google Form URL builder (`usp=pp_url`)
│   │   ├── ItemIds.cs               # MRM (10373), Ceruleum Tank (10155), 24 repairs/cycle
│   │   ├── LocalLedgerStore.cs      # Atomic PC-local audit, transaction, voyage & stock store
│   │   ├── Models.cs                # Snapshots, StorageMode, Server DTOs, and script payloads
│   │   ├── SalvageValuation.cs      # Vendor Gil calculation (`PriceLow >= 1000` heuristic)
│   │   ├── ServerSyncClient.cs      # Async HttpClient for CompanyLedger-Server `/api/v1/`
│   │   ├── SubmarineFormatter.cs    # Part class codes (W/U/S/C/Y/+), route letters, countdowns
│   │   └── SyncClient.cs            # Async HttpClient for Discord webhooks & Apps Script Web App
│   └── CompanyLedger/               # Dalamud API 15 plugin (`net10.0-windows7.0`, `win-x64`)
│       ├── Game/
│       │   ├── CompanyChestReader.cs        # InfoProxyFreeCompany + InventoryManager reads
│       │   ├── WorkshopSubmersibleReader.cs # HousingManager.WorkshopTerritory + Lumina sheets
│       │   └── TrackerService.cs            # 1 Hz throttled poller, local/server/webhook sync
│       ├── UI/
│       │   └── MainWindow.cs        # ImGui tabs: Dashboard, Submarines, Quick Log, History, Settings
│       ├── Configuration.cs         # Persisted plugin config and cached snapshots
│       ├── GlobalUsings.cs          # Shared Dalamud / Lumina / ImGui usings
│       ├── Plugin.cs                # Entrypoint, `/cledger` and `/companyledger` commands
│       └── CompanyLedger.json       # Dalamud plugin manifest
├── apps-script/
│   ├── Code.gs                      # Temporary Google Apps Script bridge (`doPost`)
│   └── README.md                    # Deployment steps for the temporary Google Sheet bridge
├── tests/
│   └── CompanyLedger.Tests/         # xUnit tests against CompanyLedger.Core
├── scripts/
│   ├── Build.ps1                    # Solution build wrapper
│   ├── Deploy-DevPlugin.ps1         # Debug build + devPlugins junction helper
│   ├── Get-DalamudLib.ps1           # Downloads Dalamud API 15 assemblies
│   └── Test.ps1                     # Offline xUnit test runner
├── docs/                            # Architecture, testing, and ClientStructs docs
└── pluginmaster.json                # Dalamud custom plugin repository manifest (JSON array)
```

## Runtime Data Flow

```text
FFXIV Client Memory / Lumina Sheets
  ├── InfoProxyFreeCompany ────────► CompanyChestReader.ReadFreeCompanyInfo()
  ├── InventoryManager (FC Gil/Pages + Bags) ► CompanyChestReader.TryReadChestSnapshot()
  └── HousingManager.WorkshopTerritory + Lumina ► WorkshopSubmersibleReader.TryReadWorkshopSubmarines()
                                         │
                                         ▼
                               TrackerService.Poll (1 Hz, guarded)
                                 ├── Updates Configuration caches (15 s save throttle)
                                 ├── Feeds ChestDeltaTracker -> RecentGilDeltas
                                 └── Triggers optional Discord webhooks off-thread
                                         │
                                         ▼
                                   MainWindow (ImGui)
                                     ├── Dashboard (chest Gil, MRM, audit, deltas)
                                     ├── Submarines (fleet build, route, timer, salvage)
                                     ├── Quick Log (Deposit / Income / Expense / Loan / Repay)
                                     └── Settings (URLs, webhook toggles, Apps Script token)
```

### Live vs. Cached Reads

- **Company Chest**: `InventoryManager.GetInventoryContainer(InventoryType.FreeCompanyGil)` is only
  marked `IsLoaded` after the player opens the FC Company Chest at least once in that game session.
  Until then, `CompanyChestReader` preserves `Configuration.LastChest` so the UI still shows the last
  known balance and marks it `[CACHED]`.
- **Chest Delta Tracking**: `ChestDeltaTracker` records a `GilDeltaRecord` only when `chestGilLoaded`
  is true and `chest.Gil` differs from `LastObservedGil`. History is capped at 50 records.
- **Submersible Fleet**: `WorkshopSubmersibleReader` runs only while `HousingManager.IsInWorkshop()`
  is true. Outside the workshop, `Configuration.CachedSubmarines` keeps the last 1–4 slot snapshots
  so return countdowns (`ReturnTimeUnix`) stay live anywhere in the game.

## Open-Source Dual-Mode Direction

CompanyLedger is evolving from a Google Sheets-coupled tool into a general open-source Free Company
finance and workshop suite with two clean usage modes:

1. **Mode 1 — Shared Self-Hosted Mode (`CompanyLedger-Server` + optional `fcfinance` Discord cog)**
   - An officer or FC hosts [CompanyLedger-Server](https://github.com/raydenhui/CompanyLedger-Server),
     a lightweight Go + SQLite (WAL) web UI and API server.
   - `CompanyLedger` pushes live chest audits, Gil deltas, submersible states, voyage loot, and
     transactions over `/api/v1/` via `ServerSyncClient` using scoped `plugin_sync` Bearer keys, while
     also saving locally to `history.json`.
   - All FC members can check dashboards and log records in the web UI, and optionally connect
     [nedyaR-cogs/fcfinance](https://github.com/raydenhui/nedyaR-cogs) for Discord commands and alerts.

2. **Mode 2 — Standalone PC-Local Mode (Plugin Only, Default)**
   - Players who do not want to host a server run only the `CompanyLedger` Dalamud plugin.
   - `LocalLedgerStore` persists chest audits, Gil deltas, deduplicated voyage loot drops,
     consumable stock snapshots, and manual transactions atomically in `<config>/history.json`,
     with full History browsing and CSV export inside the plugin UI.

### Temporary Google Sheets Bridge

For users still on Google Sheets, `GoogleSheetsTemporary` mode keeps all three legacy tiers working:

1. Pre-filled Google Form URLs via `FormUrlBuilder` (`usp=pp_url`).
2. Discord Webhook embeds via `DiscordWebhookPayloadBuilder` and `SyncClient.PostDiscordWebhookAsync`.
3. Optional Google Apps Script sync via `apps-script/Code.gs` and `SyncClient.PostAppsScriptAsync`.
