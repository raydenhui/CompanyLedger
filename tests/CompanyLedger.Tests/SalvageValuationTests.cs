using CompanyLedger.Core;

namespace CompanyLedger.Tests;

public sealed class SalvageValuationTests
{
    [Fact]
    public void Calculate_SumsSalvagedAccessoriesSeparatelyFromGeneralLoot()
    {
        var loot = new[]
        {
            new VoyageLootItem(22500, "Salvaged Ring", 4, 8_000, false),
            new VoyageLootItem(22503, "Extradimensional Bracelet", 2, 34_500, false),
            new VoyageLootItem(12345, "Fine Silver Ore", 25, 18, false),
            new VoyageLootItem(99999, "Worthless Scrap", 3, 0, false),
            new VoyageLootItem(22501, "Empty Count", 0, 13_000, false),
        };

        var (salvageGil, totalGil) = SalvageValuation.Calculate(loot);

        Assert.Equal(4 * 8_000 + 2 * 34_500, salvageGil);
        Assert.Equal(salvageGil + 25 * 18, totalGil);
    }

    [Fact]
    public void Calculate_ReturnsZeroForEmptyList()
    {
        var (salvage, total) = SalvageValuation.Calculate([]);
        Assert.Equal(0, salvage);
        Assert.Equal(0, total);
    }
}
