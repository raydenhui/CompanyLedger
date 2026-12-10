namespace CompanyLedger.Core;

public static class ItemIds
{
    /// <summary>
    /// FFXIV Item ID for Magitek Repair Materials (consumed 24 per full 4-part submarine repair).
    /// </summary>
    public const uint MagitekRepairMaterials = 10373;

    /// <summary>
    /// FFXIV Item ID for Ceruleum Tank.
    /// </summary>
    public const uint CeruleumTank = 10155;

    /// <summary>
    /// Repair materials consumed by a 4-part submersible when repairing all slots (up to 6 per slot at Rank 50+).
    /// </summary>
    public const int RepairsPerFullCycle = 24;
}
