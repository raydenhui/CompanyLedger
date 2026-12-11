# AGENTS.md

Guidance for coding agents working on CompanyLedger. Read this before changing code.

## Project

CompanyLedger is an open-source Dalamud plugin (API 15) for Final Fantasy XIV. It tracks live
Free Company Chest Gil, session Gil deltas, Magitek Repair Materials and Ceruleum Tank stock, and
Submersible fleet builds, routes, return countdowns, and salvaged accessory vendor Gil.

The project targets two ways players and Free Companies manage their data:

1. **Shared self-hosted mode (optional server + Discord cog).** Players connect the plugin to a
   lightweight self-hosted `CompanyLedger-Server` instance with a web UI and SQLite database so
   officers and members can view history and log transactions together, optionally paired with
   `nedyaR-cogs/fcfinance` for Discord commands and alerts.
2. **Standalone PC-local mode.** Players who do not want a server run only the Dalamud plugin,
   which still reads live game data and saves chest, delta, and voyage history locally on their PC.

While `CompanyLedger-Server` is being built, Google Sheets, pre-filled Google Forms, Discord
webhooks, and `apps-script/Code.gs` remain the temporary working sync backend.

## Architecture

CompanyLedger separates pure logic from Dalamud and FFXIV memory readers:

- `src/CompanyLedger.Core` — Pure `.NET 10` library with zero Dalamud, ImGui, or FFXIV client
  dependencies. Holds models (`StorageMode`), standalone PC-local history storage
  (`LocalLedgerStore`), `CompanyLedger-Server` client (`ServerSyncClient`), Gil delta tracking
  (`ChestDeltaTracker`), salvage valuation (`SalvageValuation`), submarine formatting
  (`SubmarineFormatter`), pre-filled Google Form URL generation (`FormUrlBuilder`), Discord embed
  payloads (`DiscordWebhookPayloadBuilder`), and webhook/Apps Script HTTP sync (`SyncClient`). Put
  all new testable business logic, parsers, local ledger models, and API clients here.
- `src/CompanyLedger` — Dalamud API 15 plugin shell (`net10.0-windows7.0`, `win-x64`). Reads live
  game memory in `Game/CompanyChestReader.cs` and `Game/WorkshopSubmersibleReader.cs`, polls
  safely in `Game/TrackerService.cs`, persists local snapshots in `Configuration.cs`, and renders
  the ImGui interface in `UI/MainWindow.cs`.
- `apps-script/Code.gs` — Temporary Google Apps Script Web App bridge writing only unprotected input
  cells in Google Sheets (`Overview!B58:D58, H58`, `Submarines!B11:H14`, `A19`, `C19:F19`, and
  27-column rows in `FormRecord(Current)`).
- `tests/CompanyLedger.Tests` — Offline xUnit suite targeting `CompanyLedger.Core`.

Read [docs/architecture.md](docs/architecture.md) for the file map, data flow, and dual-mode design.
Before changing game memory readers, read [docs/clientstructs.md](docs/clientstructs.md).

## Commands

The plugin project targets `net10.0-windows7.0` (`win-x64`) and requires Dalamud API 15 assemblies
(`DALAMUD_HOME` or XIVLauncher's copy). `CompanyLedger.Core` and `CompanyLedger.Tests` target
cross-platform `net10.0` and can run without Windows.

Use the scripts in `scripts/`. They validate inputs early and fail with clear errors.

```sh
# Download Dalamud API 15 assemblies if you do not have a game install
pwsh -File scripts/Get-DalamudLib.ps1

# Build the solution (Release by default)
pwsh -File scripts/Build.ps1

# Run all xUnit tests (Release by default)
pwsh -File scripts/Test.ps1

# Run a filtered subset of tests
pwsh -File scripts/Test.ps1 -Filter "FullyQualifiedName~FormUrlBuilder"

# Build Debug and link into a Dalamud devPlugins folder for in-game testing
pwsh -File scripts/Deploy-DevPlugin.ps1 -DevPluginPath <dev-plugin-folder>
```

Underlying `dotnet` commands if you need to run one step directly:

```sh
dotnet build CompanyLedger.sln -c Release
dotnet test CompanyLedger.sln -c Release
```

`Deploy-DevPlugin.ps1` runs the build itself. Do not run `Build.ps1 -Configuration Debug` before
it: Dalamud's `LocalDevPlugin` watches the linked DLL with a 500 ms debounce and reloads on every
write, so writing Debug twice reloads the plugin twice. Run `Test.ps1` (which uses Release output
and never touches the linked Debug DLL) during development, deploy once when a milestone is ready,
and do not deploy for docs-only changes.

### Scripts

Any repeatable build, test, or deploy step belongs in `scripts/` as a PowerShell 7 script.

Rules for scripts:

- Target PowerShell 7 (`pwsh`) so scripts run on Windows, Linux, and macOS.
- Start with `Set-StrictMode -Version Latest` and `$ErrorActionPreference = 'Stop'`.
- Accept paths as parameters. Never hardcode a user home directory, drive letter, or Dalamud path.
- Validate inputs before acting and print what the script will do.
- Make scripts idempotent (safe to run twice).
- Support `-WhatIf` (`SupportsShouldProcess`) on any script that writes files, downloads archives, or
  creates links.
- Keep each script concise (under 100 lines).

## Git workflow

`main` is the only long-lived branch and must always build and pass CI.

1. **Branch per feature.** Create a branch from an up-to-date `main` before the first edit. Use a
   prefix: `feat/`, `fix/`, `docs/`, `chore/`, `test/`, `refactor/`.
2. **Commit at milestones.** One commit per working stage, not per file and not one huge commit at
   the end.
3. **Push when a stage is done.** Do not sit on unpushed work across sessions.
4. **Open one pull request when the feature is complete.** The PR body explains what changed, why,
   and how it was tested (including the in-game checklist from `docs/testing.md` when plugin code
   changes).
5. **Squash merge, then delete the branch.** The squash commit message follows Conventional Commits.

Commit messages use Conventional Commits:

```
<type>(<scope>): <short summary>

<optional body: what changed and why>
```

Types in use: `feat`, `fix`, `docs`, `test`, `refactor`, `chore`, `perf`. Scope is the area (`core`,
`plugin`, `ui`, `apps-script`, `scripts`, `ci`, `repo`).

Never force-push to `main`. Never commit directly to `main`.

### Releases

Push a `vX.Y.Z` tag to trigger `.github/workflows/release.yml`, which builds `latest.zip` via
`DalamudPackager`, creates a GitHub release, and updates `pluginmaster.json` on `main`.

Before tagging a release, read the full commit history since the last tag so release notes include
every change:

```sh
git log --oneline "$(git describe --tags --abbrev=0)..main"
```

Keep `pluginmaster.json` a JSON array (`[...]`), even when it holds a single plugin entry, or
Dalamud cannot parse the repository manifest.

## Testing

Run `pwsh -File scripts/Test.ps1` before opening a pull request. Read [docs/testing.md](docs/testing.md)
for test layout, naming (`Method_Behaviour_WhenCondition`), CI test-count floors, and the in-game
checklist.

- Put every testable decision, formatter, parser, valuation rule, payload builder, and HTTP client
  test in `tests/CompanyLedger.Tests` against `CompanyLedger.Core`.
- Keep CI's `MINIMUM_TESTS` floor in `.github/workflows/ci.yml` up to date when you add new tests.
- Keep pure logic out of ImGui `Draw` and unsafe memory readers so it stays testable offline.

## Logging and performance

- Never log or allocate on the ImGui `Draw` loop per frame without a user action or state change.
- Guard `IFramework.Update` callbacks (`TrackerService.Poll`) with `try/catch` and throttle heavy
  reads (`PollInterval` is 1 second; config saves throttle to every 15 seconds) so exceptions never
  escape into the game frame.
- Run all HTTP sync calls (`SyncClient`) asynchronously off the game framework thread (`Task.Run`
  with explicit error capture). Never block the main UI thread on network I/O.
- Never log Discord webhook URLs, Apps Script `SYNC_TOKEN` values, or future server API tokens.

## Writing

Write plain text. Use short sentences and common words.

- Say "use" not "utilize". Say "start" not "initialize". Say "check" not "ascertain".
- One idea per sentence. Explain what the reader needs to know and do not pad.
- Comments explain *why*, not *what*.

Update `README.md`, `docs/architecture.md`, and `docs/testing.md` in the same pull request whenever
plugin behavior, configuration, or sync endpoints change.

## Boundaries

**Always**

- Run build and tests before opening a pull request.
- Add unit tests in `CompanyLedger.Tests` for new pure logic in `CompanyLedger.Core`.
- Update `docs/architecture.md`, `docs/clientstructs.md`, and `docs/testing.md` when changing game
  memory readers, config schema, or sync behavior.
- Keep `src/CompanyLedger/packages.lock.json` in sync if NuGet references change (`Dalamud.NET.SDK`
  uses it during builds).
- Redact webhooks, `SYNC_TOKEN`, and API keys in logs, screenshots, and PR bodies.

**Never**

- Add NuGet packages without confirming with the maintainer.
- Add personal Free Company URLs, spreadsheet IDs, or credentials to new open-source defaults.
- Commit secrets, player config backups, or build outputs (`bin/`, `obj/`, `TestResults/`).
- Commit directly to `main` or force-push.
- Log inside ImGui `Draw` or run synchronous network requests on the game thread.

## Small changes

Make the smallest change that reaches the goal. Do not rename symbols, reformat unrelated files, or
add abstractions for speculative future needs. Keep refactors local to the task.

## Known limitations

- **Chest container loading.** `InventoryManager` marks `FreeCompanyGil` and `FreeCompanyPage1..5`
  loaded only after the player opens the Company Chest once in the current session. `CompanyChestReader`
  falls back to the cached `LastChest` snapshot when containers are not loaded.
- **Workshop visibility.** `HousingManager.WorkshopTerritory` is populated only while the player is
  inside the FC Company Workshop. `Configuration.CachedSubmarines` preserves the last snapshot when
  outside.
- **Salvage heuristic.** `SalvageValuation` identifies salvaged accessories using
  `PriceLow >= 1000` Gil so valuation works identically across EN/JA/DE/FR clients without hardcoded
  localized item names. Non-accessory high-vendor items (if added to voyage tables later) would also
  be counted under this threshold.
- **Sheets schema coupling.** `FormUrlBuilder` and `apps-script/Code.gs` rely on fixed Google Form
  entry IDs and fixed cell/column positions in the Astrovalian Google Sheet template until
  `CompanyLedger-Server` and standalone local history storage replace them.
- **Windows target.** The Dalamud plugin assembly targets `net10.0-windows7.0` (`win-x64`) because
  FFXIV and Dalamud run on Windows (or Wine/Proton on Linux).
