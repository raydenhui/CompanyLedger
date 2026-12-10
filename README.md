# CompanyLedger

An FFXIV Dalamud (API 15) plugin for tracking live **Free Company Chest Gil**, session Gil deltas, **Magitek Repair Materials** / **Ceruleum Tank** stock, and **Submersible Fleet** builds, routes, return timers, and salvaged accessory values — built to sync seamlessly with your FC Google Sheet, Google Form, and Discord.

## Features

- **Live Company Chest & Stock Monitor**
  - Reads `InventoryManager.GetFreeCompanyGil()`, guards against unloaded chest containers, and tracks session Gil deltas.
  - Counts **Magitek Repair Materials** (`10373`) and **Ceruleum Tanks** (`10155`) across `FreeCompanyPage1..5` + player bags, and computes remaining full repair cycles (`Total MRM / 24`).
- **Submersible Fleet & Salvage Valuation**
  - Reads all 4 submersibles from `HousingManager.WorkshopTerritory` (`Name`, `Rank`, `Hull/Stern/Bow/Bridge` build code, current exploration route letters, live return countdown, and NPC vendor Gil value of last-voyage salvaged accessories across all client languages).
  - Caches last-known Chest and Fleet snapshots so timers and balances stay visible outside the Company Workshop.
- **Three Integration Tiers**
  1. **Zero-Setup Pre-filled Google Form Links**: Opens your FC Google Form with `Member`, `Date`, `Category`, `Amount`, and `Details` already filled in (`viewform?usp=pp_url&entry....`).
  2. **Discord Webhooks**: 1-click Chest snapshot / Fleet status embeds plus optional automatic background alerts on large Chest Gil changes or Submersible returns.
  3. **Optional 1-Click Sheet Sync (`apps-script/Code.gs`)**: Writes Chest Audits directly to `Overview!B58:D58, H58`, updates `Submarines!B11:H14` & consumables `A19, C19:F19` without touching formulas, and appends transactions to `FormRecord(Current)`.

## Installation

Add this custom plugin repository URL in Dalamud (`/xlsettings` → **Experimental → Custom Plugin Repositories**):

```text
https://raw.githubusercontent.com/raydenhui/CompanyLedger/main/pluginmaster.json
```

*(Push at least one tagged `vX.Y.Z` release so `releases/latest/download/latest.zip` exists for Dalamud downloads.)*

## Commands

- `/cledger` (or `/companyledger`): Toggle the main UI window.
- `/cledger gil`: Refresh and print current Chest Gil, MRM count, repair cycles, and Ceruleum Tanks in chat.

## Building & Testing

Requires .NET 10 SDK and Dalamud API 15 libraries (either a local XIVLauncher copy or downloaded with `scripts/Get-DalamudLib.ps1`):

```sh
pwsh -File scripts/Get-DalamudLib.ps1
dotnet build CompanyLedger.sln -c Release
dotnet test tests/CompanyLedger.Tests/CompanyLedger.Tests.csproj -c Release
```

## License

Apache-2.0
