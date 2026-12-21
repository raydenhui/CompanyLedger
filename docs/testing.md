# Testing

CompanyLedger separates offline-testable domain logic in `CompanyLedger.Core` from live Dalamud and
FFXIV memory integrations in `CompanyLedger`.

## Unit Tests

Put all pure logic tests in `tests/CompanyLedger.Tests/` using xUnit.

- **Naming**: Name tests `Method_Behaviour_WhenCondition` (or use descriptive `[Theory]` cases).
- **No mocking of static helpers**: Call pure helpers such as `SubmarineFormatter` and
  `SalvageValuation` directly.
- **HTTP client tests**: Test `ServerSyncClient` using an in-memory fake `HttpMessageHandler` so
  tests stay fast and offline.
- **Specific assertions**: Assert exact output strings, JSON fields, and status values instead of only
  checking non-null results.

Run the suite locally (Release mode does not touch linked Debug dev-plugin files):

```sh
pwsh -File scripts/Test.ps1
```

Run a filtered subset:

```sh
pwsh -File scripts/Test.ps1 -Filter "FullyQualifiedName~ChestDeltaTracker"
```

### CI Verification

GitHub Actions (`.github/workflows/ci.yml`) runs on every push to `main` and every pull request on
`windows-latest`:

1. Downloads Dalamud API 15 libraries via `scripts/Get-DalamudLib.ps1`.
2. Validates `pluginmaster.json`, `src/CompanyLedger/CompanyLedger.json`, and all `scripts/*.ps1`
   PowerShell syntax.
3. Builds `CompanyLedger.sln` in `Release`.
4. Runs `CompanyLedger.Tests` (`--no-build`), enforces the `MINIMUM_TESTS` count floor, and uploads
   `.trx` test results.
5. Verifies `DalamudPackager` produced `latest.zip` containing `CompanyLedger.dll`,
   `CompanyLedger.Core.dll`, and `CompanyLedger.json`.

Update `MINIMUM_TESTS` in `.github/workflows/ci.yml` whenever you add new test cases.

## Code Coverage

`CompanyLedger.Core` holds pure domain logic and should keep high test coverage as new features
(local storage, server API client, voyage history) are added:

```sh
dotnet test tests/CompanyLedger.Tests/CompanyLedger.Tests.csproj -c Release --collect:"Code Coverage"
```

UI windows (`UI/`), `Plugin.cs`, and unsafe `FFXIVClientStructs` memory readers (`Game/`) depend on a
running FFXIV client and are verified through the in-game checklist below.

## In-Game Test Checklist

Changes to `src/CompanyLedger/` (`CompanyChestReader`, `WorkshopSubmersibleReader`, `TrackerService`,
`MainWindow`, `Configuration`, or `Plugin`) require live verification in FFXIV before merging.

Deploy once when your code milestone is complete:

```sh
pwsh -File scripts/Deploy-DevPlugin.ps1 -DevPluginPath "<XIVLauncher>\devPlugins"
```

Include a filled-in checklist in the pull request body:

```markdown
### In-game test

**Setup**
- Plugin built and linked with `scripts/Deploy-DevPlugin.ps1`, loaded in Dalamud, `/cledger` opens the main window.
- Logged into a character who belongs to a Free Company.

**Steps & Expected**
1. Before opening the Company Chest:
   - Header shows FC name, rank, and member counts; chest status shows `CACHED` (or prompt to open chest on first run) without errors in `dalamud.log`.
2. Open the FC Company Chest, deposit or withdraw Gil, and click `Refresh` (or wait 1 second):
   - Dashboard switches to `LIVE`, updates Chest Gil, MRM count, repair cycles, and Ceruleum Tanks, and adds the exact delta row under `Session & Recent Company Chest Gil Deltas`.
   - `/cledger gil` prints matching numbers in chat.
3. Enter the Company Workshop (then exit back outside):
   - Submarines tab switches to `LIVE IN WORKSHOP`, shows up to 4 submersibles with name, rank, build code, route letters, return timer, and salvaged accessory value.
   - Outside the workshop, tab switches to `CACHED` and keeps countdown timers accurate.
4. Quick Log, History & sync modes:
   - In **Standalone (PC Local)** mode, observe a Chest Gil change and confirm an unlinked entry appears under `Observed Chest Gil Changes`, click `Prefill Log`, save with shorthand (`450k`), verify `Overview` + `Log & History` update, check local return clock times in `Workshop`, test toggling workshop tracking off (for AutoRetainer/SubmarineTracker users), switch FCs via the header switcher, and click `Export Backup JSON`.
   - In **CompanyLedger-Server (Companion)** mode, click `Test Server Connection`, test `Refresh Categories from Server`, verify per-FC `ServerFcId` / `ServerUrlOverride` routing, run `Send Chest Audit` and `Sync Workshop Now`, confirm `Last Sync` updates cleanly, and verify entries appear in the Web UI with zero leaked API keys in `dalamud.log`.

**If it fails**
- Chest stuck on `CACHED`: confirm the player actually opened the Company Chest tab in game during this session.
- Submarines empty: enter the Company Workshop room once so `HousingManager.WorkshopTerritory` loads.
- Build failed during deploy: close the game or unload CompanyLedger in Dalamud if the DLL is locked, then re-run `Deploy-DevPlugin.ps1`.
```
