# ClientStructs & Lumina Notes

This document tracks every `FFXIVClientStructs` pointer, `InventoryType`, and Lumina Excel sheet
that `src/CompanyLedger/Game/` depends on so game patch updates are quick to audit.

## Active Game Surfaces

### Free Company Metadata (`CompanyChestReader.ReadFreeCompanyInfo`)

- Struct: `FFXIVClientStructs.FFXIV.Client.UI.Info.InfoProxyFreeCompany.Instance()`
- Guard: `proxy == null || proxy->Id == 0`, then check `proxy->NameString` is non-empty.
- Fields read: `Id`, `NameString`, `MasterString`, `Rank`, `OnlineMembers`, `TotalMembers`.

### Company Chest Gil & Consumables (`CompanyChestReader.TryReadChestSnapshot`)

- Struct: `FFXIVClientStructs.FFXIV.Client.Game.InventoryManager.Instance()`
- Containers:
  - `InventoryType.FreeCompanyGil` -> checked via `GetInventoryContainer(...)->IsLoaded`, read via
    `inv->GetFreeCompanyGil()`.
  - `InventoryType.FreeCompanyPage1` .. `InventoryType.FreeCompanyPage5` -> checked via `IsLoaded`,
    read via `inv->GetItemCountInContainer(itemId, page, false, 0)`.
- Player inventory fallback: `inv->GetInventoryItemCount(itemId, false, false, false, 0)`.
- Tracked items (`ItemIds.cs`):
  - `10373`: Magitek Repair Materials (`24` consumed per full 4-part submersible repair).
  - `10155`: Ceruleum Tank.

### Company Workshop Submersibles (`WorkshopSubmersibleReader.TryReadWorkshopSubmarines`)

- Struct: `FFXIVClientStructs.FFXIV.Client.Game.HousingManager.Instance()`
- Guard: `housing == null || !housing->IsInWorkshop() || housing->WorkshopTerritory == null`.
- Array: `housing->WorkshopTerritory->Submersible.Data` (up to 4 slots).
- Fields read per slot:
  - `NameString`, `RankId`, `HullId`, `SternId`, `BowId`, `BridgeId`
  - `CurrentExplorationPoints` (`Span<byte>`)
  - `ReturnTime` (`uint` Unix seconds; `0` means idle)
  - `CurrentExp`, `NextLevelExp`
  - `GatheredData` (`Span<HousingWorkshopSubmarineGathered>`: `Point`, `ItemIdPrimary`,
    `ItemCountPrimary`, `ItemHQPrimary`, `ItemIdAdditional`, `ItemCountAdditional`,
    `ItemHQAdditional`; raw item IDs above `1_000_000` are normalized by subtracting `1_000_000`).

### Lumina Excel Sheets (`IDataManager.GetExcelSheet<T>()`)

- `SubmarinePart`: maps part row IDs (`HullId`, `SternId`, `BowId`, `BridgeId`) to `Class`
  (`1..5` standard `W/U/S/C/Y`, `6..10` modified `W+/U+/S+/C+/Y+`).
- `SubmarineExploration`: maps each `CurrentExplorationPoints` byte to `Location` sector letter.
- `Item`: maps gathered item IDs to localized `Name` and NPC sell price `PriceLow`.
  - `SalvageValuation.SalvagedAccessoryMinVendorPrice` uses `PriceLow >= 1000` to identify vendor
    salvaged accessories cleanly across EN/JA/DE/FR clients.

## Patch Verification Checklist

When Dalamud bumps `DalamudApiLevel` or a new FFXIV patch updates `FFXIVClientStructs`:

1. Update `Dalamud.NET.SDK` version in `src/CompanyLedger/CompanyLedger.csproj` and manifest
   `DalamudApiLevel` in `pluginmaster.json`.
2. Re-download Dalamud libraries (`pwsh -File scripts/Get-DalamudLib.ps1 -Force`).
3. Verify `InfoProxyFreeCompany`, `InventoryManager`, and `HousingManager.WorkshopTerritory->Submersible`
   still compile cleanly with `pwsh -File scripts/Build.ps1`.
4. Run the in-game checklist in [docs/testing.md](testing.md) inside an FC house and Workshop.
