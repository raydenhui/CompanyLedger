# CompanyLedger

[![CI](https://github.com/raydenhui/CompanyLedger/actions/workflows/ci.yml/badge.svg)](https://github.com/raydenhui/CompanyLedger/actions/workflows/ci.yml)
[![License](https://img.shields.io/badge/license-Apache--2.0-blue.svg)](LICENSE)
[![Dalamud](https://img.shields.io/badge/Dalamud-API%2015-5c6bc0.svg)](https://dalamud.dev/)

An open-source FFXIV Dalamud (API 15) plugin for tracking live **Free Company Chest Gil**, session Gil deltas, **Magitek Repair Materials** / **Ceruleum Tank** stock, and **Submersible Fleet** builds, routes, return timers, and salvaged accessory vendor values.

## Usage Modes (Open-Source Architecture)

CompanyLedger is designed so players and Free Companies can choose how to store and share their data:

1. **Shared Self-Hosted Mode (planned primary):** Connect the plugin to [CompanyLedger-Server](https://github.com/raydenhui/CompanyLedger-Server), a lightweight self-hosted web UI + SQLite backend, so all FC members can view history and log transactions together (optionally paired with [nedyaR-cogs/fcfinance](https://github.com/raydenhui/nedyaR-cogs) for Discord bot integration).
2. **Standalone PC-Local Mode (planned):** Use only the Dalamud plugin with no server. The plugin reads live Chest and Submersible data and keeps full audit, delta, and voyage history locally on your PC.
3. **Temporary Google Sheets & Discord Bridge (available today):** Uses pre-filled Google Form links, Discord Webhooks, and optional 1-click Google Apps Script (`apps-script/Code.gs`) sync while `CompanyLedger-Server` and local history storage are being built.

## Features

- **Live Company Chest & Stock Monitor**
  - Reads `InventoryManager.GetFreeCompanyGil()`, guards against unloaded chest containers, and tracks session Gil deltas.
  - Counts **Magitek Repair Materials** (`10373`) and **Ceruleum Tanks** (`10155`) across `FreeCompanyPage1..5` + player bags, and computes remaining full repair cycles (`Total MRM / 24`).
- **Submersible Fleet & Salvage Valuation**
  - Reads all 4 submersibles from `HousingManager.WorkshopTerritory` (`Name`, `Rank`, `Hull/Stern/Bow/Bridge` build code, current exploration route letters, live return countdown, and NPC vendor Gil value of last-voyage salvaged accessories across all client languages).
  - Caches last-known Chest and Fleet snapshots so timers and balances stay visible outside the Company Workshop.
- **Current Integration Tiers**
  1. **Pre-filled Google Form Links:** Opens a Google Form with `Member`, `Date`, `Category`, `Amount`, and `Details` already filled in (`viewform?usp=pp_url&entry....`).
  2. **Discord Webhooks:** 1-click Chest snapshot / Fleet status embeds plus optional automatic background alerts on large Chest Gil changes or Submersible returns.
  3. **Optional 1-Click Sheet Sync (`apps-script/Code.gs`):** Writes Chest Audits to `Overview!B58:D58, H58`, updates `Submarines!B11:H14` & consumables `A19, C19:F19` without touching formulas, and appends transactions to `FormRecord(Current)`.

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
