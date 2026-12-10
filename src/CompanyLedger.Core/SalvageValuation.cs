namespace CompanyLedger.Core;

public static class SalvageValuation
{
    /// <summary>
    /// FFXIV salvaged accessories sold to vendors (Ring/Bracelet/Earring/Necklace)
    /// all carry NPC sell values >= 1,000 Gil (ranging from 8,000 to 34,500 Gil).
    /// Using PriceLow >= 1000 identifies them cleanly across all client languages.
    /// </summary>
    public const uint SalvagedAccessoryMinVendorPrice = 1000;

    public static (long SalvagedAccessoriesGil, long TotalVendorGil) Calculate(
        IEnumerable<VoyageLootItem> items)
    {
        long salvageGil = 0;
        long totalGil = 0;

        foreach (var item in items)
        {
            if (item.Quantity <= 0 || item.VendorPriceEach == 0)
                continue;

            var value = item.TotalVendorGil;
            totalGil += value;
            if (item.VendorPriceEach >= SalvagedAccessoryMinVendorPrice)
                salvageGil += value;
        }

        return (salvageGil, totalGil);
    }
}
