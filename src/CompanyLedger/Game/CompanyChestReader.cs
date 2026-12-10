using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Info;

namespace CompanyLedger.Game;

public sealed unsafe class CompanyChestReader
{
    private static readonly InventoryType[] FreeCompanyPages =
    [
        InventoryType.FreeCompanyPage1,
        InventoryType.FreeCompanyPage2,
        InventoryType.FreeCompanyPage3,
        InventoryType.FreeCompanyPage4,
        InventoryType.FreeCompanyPage5,
    ];

    public FreeCompanyInfo? ReadFreeCompanyInfo()
    {
        var proxy = InfoProxyFreeCompany.Instance();
        if (proxy == null || proxy->Id == 0)
            return null;

        var name = proxy->NameString.Trim();
        if (string.IsNullOrWhiteSpace(name))
            return null;

        return new FreeCompanyInfo(
            Id: proxy->Id,
            Name: name,
            Master: proxy->MasterString.Trim(),
            Rank: proxy->Rank,
            OnlineMembers: proxy->OnlineMembers,
            TotalMembers: proxy->TotalMembers);
    }

    public (bool ChestGilLoaded, ChestSnapshot? Snapshot) TryReadChestSnapshot(ChestSnapshot? previous)
    {
        var inv = InventoryManager.Instance();
        if (inv == null)
            return (false, previous);

        var bagMrm = inv->GetInventoryItemCount(ItemIds.MagitekRepairMaterials, false, false, false, 0);
        var bagCeruleum = inv->GetInventoryItemCount(ItemIds.CeruleumTank, false, false, false, 0);

        var gilContainer = inv->GetInventoryContainer(InventoryType.FreeCompanyGil);
        var gilLoaded = gilContainer != null && gilContainer->IsLoaded;
        var gil = gilLoaded ? inv->GetFreeCompanyGil() : (previous?.Gil ?? 0);

        var chestPagesLoaded = IsAnyChestPageLoaded(inv);
        var chestMrm = chestPagesLoaded
            ? SumInChest(inv, ItemIds.MagitekRepairMaterials)
            : (previous?.ChestMrmCount ?? 0);
        var chestCeruleum = chestPagesLoaded
            ? SumInChest(inv, ItemIds.CeruleumTank)
            : (previous?.ChestCeruleumCount ?? 0);

        if (!gilLoaded && previous is null && bagMrm == 0 && bagCeruleum == 0)
            return (false, null);

        var snapshot = new ChestSnapshot(
            Gil: gil,
            ChestMrmCount: chestMrm,
            BagMrmCount: bagMrm,
            ChestCeruleumCount: chestCeruleum,
            BagCeruleumCount: bagCeruleum,
            CapturedAtUtc: DateTimeOffset.UtcNow);

        return (gilLoaded, snapshot);
    }

    private static bool IsAnyChestPageLoaded(InventoryManager* inv)
    {
        foreach (var page in FreeCompanyPages)
        {
            var container = inv->GetInventoryContainer(page);
            if (container != null && container->IsLoaded)
                return true;
        }
        return false;
    }

    private static int SumInChest(InventoryManager* inv, uint itemId)
    {
        var total = 0;
        foreach (var page in FreeCompanyPages)
        {
            var container = inv->GetInventoryContainer(page);
            if (container == null || !container->IsLoaded)
                continue;
            total += inv->GetItemCountInContainer(itemId, page, false, 0);
        }
        return total;
    }
}
