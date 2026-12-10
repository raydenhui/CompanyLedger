using FFXIVClientStructs.FFXIV.Client.Game;

namespace CompanyLedger.Game;

public sealed unsafe class WorkshopSubmersibleReader
{
    private readonly IDataManager _dataManager;

    public WorkshopSubmersibleReader(IDataManager dataManager)
    {
        _dataManager = dataManager;
    }

    public List<SubmarineSnapshot>? TryReadWorkshopSubmarines()
    {
        var housing = HousingManager.Instance();
        if (housing == null || !housing->IsInWorkshop() || housing->WorkshopTerritory == null)
            return null;

        var data = housing->WorkshopTerritory->Submersible.Data;
        var partSheet = _dataManager.GetExcelSheet<SubmarinePart>();
        var explorationSheet = _dataManager.GetExcelSheet<SubmarineExploration>();
        var itemSheet = _dataManager.GetExcelSheet<Item>();
        var now = DateTimeOffset.UtcNow;

        var result = new List<SubmarineSnapshot>(4);
        for (var i = 0; i < data.Length && i < 4; i++)
        {
            ref var sub = ref data[i];
            var name = (sub.NameString ?? string.Empty).Trim();
            if (sub.RankId == 0 && name.Length == 0)
                continue;

            var buildCode = SubmarineFormatter.FormatBuildCode(
                GetPartClass(partSheet, sub.HullId),
                GetPartClass(partSheet, sub.SternId),
                GetPartClass(partSheet, sub.BowId),
                GetPartClass(partSheet, sub.BridgeId));

            var routeCode = ReadRouteCode(explorationSheet, sub.CurrentExplorationPoints);
            var loot = ReadGatheredLoot(itemSheet, sub.GatheredData);
            var (salvageGil, totalVendorGil) = SalvageValuation.Calculate(loot);

            result.Add(new SubmarineSnapshot(
                SlotIndex: i + 1,
                Name: name.Length > 0 ? name : $"Sub {i + 1}",
                Rank: sub.RankId,
                BuildCode: buildCode,
                RouteCode: routeCode,
                ReturnTimeUnix: sub.ReturnTime,
                CurrentExp: sub.CurrentExp,
                NextLevelExp: sub.NextLevelExp,
                SalvagedAccessoriesGil: salvageGil,
                TotalVendorGil: totalVendorGil,
                LastLoot: loot,
                CapturedAtUtc: now));
        }

        return result;
    }

    private static ushort GetPartClass(Lumina.Excel.ExcelSheet<SubmarinePart>? sheet, ushort partRowId)
    {
        if (sheet is null || partRowId == 0)
            return 0;
        return sheet.GetRowOrDefault(partRowId)?.Class ?? 0;
    }

    private static string ReadRouteCode(
        Lumina.Excel.ExcelSheet<SubmarineExploration>? sheet,
        Span<byte> points)
    {
        if (sheet is null)
            return "-";

        var letters = new List<string>(points.Length);
        foreach (var pointId in points)
        {
            if (pointId == 0)
                continue;
            if (sheet.GetRowOrDefault(pointId) is { } row)
            {
                var loc = row.Location.ExtractText().Trim();
                if (loc.Length > 0)
                    letters.Add(loc);
            }
        }
        return SubmarineFormatter.FormatRoute(letters);
    }

    private static List<VoyageLootItem> ReadGatheredLoot(
        Lumina.Excel.ExcelSheet<Item>? itemSheet,
        Span<HousingWorkshopSubmarineGathered> gathered)
    {
        var items = new List<VoyageLootItem>();
        foreach (ref readonly var entry in gathered)
        {
            if (entry.Point == 0)
                continue;

            AddLoot(items, itemSheet, entry.ItemIdPrimary, entry.ItemCountPrimary, entry.ItemHQPrimary);
            AddLoot(items, itemSheet, entry.ItemIdAdditional, entry.ItemCountAdditional, entry.ItemHQAdditional);
        }
        return items;
    }

    private static void AddLoot(
        List<VoyageLootItem> dest,
        Lumina.Excel.ExcelSheet<Item>? itemSheet,
        uint rawItemId,
        ushort count,
        bool isHq)
    {
        if (rawItemId == 0 || count == 0)
            return;

        var itemId = rawItemId > 1_000_000 ? rawItemId - 1_000_000 : rawItemId;
        var row = itemSheet?.GetRowOrDefault(itemId);
        var name = row?.Name.ExtractText() ?? $"Item #{itemId}";
        var priceLow = row?.PriceLow ?? 0;

        dest.Add(new VoyageLootItem(
            ItemId: itemId,
            Name: string.IsNullOrWhiteSpace(name) ? $"Item #{itemId}" : name,
            Quantity: count,
            VendorPriceEach: priceLow,
            IsHq: isHq));
    }
}
