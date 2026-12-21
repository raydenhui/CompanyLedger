# Architecture

This document describes CompanyLedger's file layout, runtime data flow, and dual-mode open-source
direction.

## File Map

```text
CompanyLedger/
├── src/
│   ├── CompanyLedger.Core/          # Pure .NET 10 logic (offline-testable, no Dalamud refs)
│   │   ├── ChestDeltaTracker.cs     # Session & persisted Gil delta history (bounded ring list)
│   │   ├── GilParser.cs             # Offline Gil shorthand parser (450k, 1.5m, 1,250,000 Gil)
│   │   ├── ItemIds.cs               # MRM (10373), Ceruleum Tank (10155), 24 repairs/cycle
│   │   ├── LocalLedgerStore.cs      # Atomic PC-local audit, delta, tx, voyage, stock & JSON export
│   │   ├── Models.cs                # Snapshots, FcProfileKey/State, StorageMode, SyncResult & DTOs
│   │   ├── MultiFcLedgerManager.cs  # Isolated per-FC history-<fcKey>.json stores & legacy migration
│   │   ├── SalvageValuation.cs      # Vendor Gil calculation (`PriceLow >= 1000` heuristic)
│   │   ├── ServerSyncClient.cs      # Async HttpClient for `/api/v1/` with `X-FC-ID` routing
│   │   └── SubmarineFormatter.cs    # Part codes (W/U/S/C/Y/+), route letters, timers & local clock time
│   └── CompanyLedger/               # Dalamud API 15 plugin (`net10.0-windows7.0`, `win-x64`)
│       ├── Game/
│       │   ├── CompanyChestReader.cs        # InfoProxyFreeCompany + InventoryManager reads
│       │   ├── WorkshopSubmersibleReader.cs # HousingManager.WorkshopTerritory + Lumina sheets
│       │   └── TrackerService.cs            # 1 Hz throttled poller, auto delta capture & server sync
│       ├── UI/
│       │   └── MainWindow.cs        # Mode-adaptive ImGui: Standalone tabs or Companion monitor
│       ├── Configuration.cs         # Persisted plugin config and cached snapshots
│       ├── GlobalUsings.cs          # Shared Dalamud / Lumina / ImGui usings
│       ├── Plugin.cs                # Entrypoint, `/cledger` and `/companyledger` commands
│       └── CompanyLedger.json       # Dalamud plugin manifest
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
                                 └── Records local voyages/stock and syncs server off-thread
                                         │
                                         ▼
                                   MainWindow (ImGui)
                                     ├── Standalone: Overview / Log & History / Workshop / Settings
                                     └── Companion: Live Sync Status, Quick Audit, Fleet Readout & Settings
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

CompanyLedger is an open-source Free Company finance and workshop suite with two usage modes:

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
