# CompanyLedger

[![CI](https://github.com/raydenhui/CompanyLedger/actions/workflows/ci.yml/badge.svg)](https://github.com/raydenhui/CompanyLedger/actions/workflows/ci.yml)
[![License](https://img.shields.io/badge/license-Apache--2.0-blue.svg)](LICENSE)
[![Dalamud](https://img.shields.io/badge/Dalamud-API%2015-5c6bc0.svg)](https://dalamud.dev/)

An open-source FFXIV Dalamud (API 15) plugin for tracking live **Free Company Chest Gil**, session Gil deltas, **Magitek Repair Materials** / **Ceruleum Tank** stock, and **Submersible Fleet** builds, routes, return timers, and salvaged accessory vendor values.

## Usage Modes (Open-Source Architecture)

CompanyLedger is built so players and Free Companies can choose how to store and share their data:

1. **Standalone PC-Local Mode (Default):** Run only the Dalamud plugin with no server. `TrackerService` auto-captures observed Company Chest Gil changes, deduplicated voyage loot history, and consumable stock snapshots into per-FC `LocalLedgerStore` files (`history-<fcKey>.json`, auto-migrated from legacy `history.json`), presented in a slim UI (**Overview**, **Log & History**, optional **Workshop**) with shorthand Gil input (`450k`, `1.5m`), editable local categories, and 1-click JSON backup / CSV export.
2. **Server Companion Mode:** Connect the plugin to [CompanyLedger-Server](https://github.com/raydenhui/CompanyLedger-Server) for a lightweight sync monitor (`Companion` + `Settings`), pushing live Company Chest deltas/audits and optional Submersible fleet/stock telemetry (with `X-FC-ID` / `X-FC-Game-ID` multi-FC routing and server-synced categories) while managing full finances, presets, savings goals, and approvals in the Web UI.

## Features

- **Multi-FC Workspaces & Profiles**
  - Tracks separate Free Companies cleanly via `FcProfileKey` and `MultiFcLedgerManager`, isolating local ledgers (`history-<fcKey>.json`), chest caches, submarine fleets, and optional per-FC server URL/ID overrides.
  - Migrates legacy single-FC `history.json` automatically to the first detected FC.
- **Live Company Chest & Stock Monitor**
  - Reads `InventoryManager.GetFreeCompanyGil()`, guards against unloaded chest containers, and automatically captures Chest Gil deltas locally or to `CompanyLedger-Server`.
  - Counts **Magitek Repair Materials** (`10373`) and **Ceruleum Tanks** (`10155`) across `FreeCompanyPage1..5` + player bags, and computes remaining full repair cycles (`Total MRM / 24`).
- **Optional Submersible Fleet & Salvage Valuation**
  - Reads all 4 submersibles from `HousingManager.WorkshopTerritory` (`Name`, `Rank`, `Hull/Stern/Bow/Bridge` build code, exploration route letters, rollover-safe countdown, local return clock time, and NPC vendor Gil value of last-voyage salvaged accessories across all client languages).
  - Can be disabled globally or per-FC if you already track workshops with AutoRetainer or SubmarineTracker.
  - Caches last-known Chest and Fleet snapshots so timers and balances stay visible outside the Company Workshop.
- **Quick Log, Custom Categories & JSON Server Migration**
  - Accepts Gil shorthand (`450k`, `1.5m`, `1,250,000 Gil`), editable standalone income/expense categories, one-click category refresh from `CompanyLedger-Server`, 1-click prefill from auto-captured Chest deltas in Standalone mode, and 1-click JSON backup export (`companyledger-backup.json`) compatible with `CompanyLedger-Server`'s `/api/v1/import/local-json` importer.

## Installation

Add this custom plugin repository URL in Dalamud (`/xlsettings` → **Experimental → Custom Plugin Repositories**):

```text
https://raw.githubusercontent.com/raydenhui/CompanyLedger/main/pluginmaster.json
```

## Commands

- `/cledger` (or `/companyledger`): Toggle the main UI window.
- `/cledger gil`: Refresh and print current Chest Gil, MRM count, repair cycles, and Ceruleum Tanks in chat.

## Building & Testing

Requires .NET 10 SDK, PowerShell 7 (`pwsh`), and Dalamud API 15 libraries (either a local XIVLauncher copy or downloaded with `scripts/Get-DalamudLib.ps1`):

```sh
pwsh -File scripts/Get-DalamudLib.ps1
pwsh -File scripts/Build.ps1
pwsh -File scripts/Test.ps1
```

For local in-game testing, build and link into Dalamud's `devPlugins` folder:

```sh
pwsh -File scripts/Deploy-DevPlugin.ps1 -DevPluginPath "<XIVLauncher>\devPlugins"
```

See [docs/architecture.md](docs/architecture.md), [docs/testing.md](docs/testing.md), and [docs/clientstructs.md](docs/clientstructs.md) for architecture details, test conventions, and in-game verification checklists.

## License

Apache-2.0
