using System.Text.Json.Serialization;

namespace CompanyLedger.Core;

public sealed record FreeCompanyInfo(
    ulong Id,
    string Name,
    string Master,
    byte Rank,
    ushort OnlineMembers,
    ushort TotalMembers);

public sealed record ChestSnapshot(
    uint Gil,
    int ChestMrmCount,
    int BagMrmCount,
    int ChestCeruleumCount,
    int BagCeruleumCount,
    DateTimeOffset CapturedAtUtc)
{
    [JsonIgnore]
    public int TotalMrm => ChestMrmCount + BagMrmCount;

    [JsonIgnore]
    public int TotalCeruleum => ChestCeruleumCount + BagCeruleumCount;

    [JsonIgnore]
    public int FullRepairCyclesLeft => TotalMrm / ItemIds.RepairsPerFullCycle;
}

public sealed record GilDeltaRecord(
    DateTimeOffset TimestampUtc,
    uint PreviousGil,
    uint NewGil,
    long Delta,
    string? Note = null);

public sealed record VoyageLootItem(
    uint ItemId,
    string Name,
    int Quantity,
    uint VendorPriceEach,
    bool IsHq)
{
    [JsonIgnore]
    public long TotalVendorGil => (long)Quantity * VendorPriceEach;
}

public sealed record SubmarineSnapshot(
    int SlotIndex,
    string Name,
    byte Rank,
    string BuildCode,
    string RouteCode,
    uint ReturnTimeUnix,
    uint CurrentExp,
    uint NextLevelExp,
    long SalvagedAccessoriesGil,
    long TotalVendorGil,
    IReadOnlyList<VoyageLootItem> LastLoot,
    DateTimeOffset CapturedAtUtc);

public enum TransactionKind
{
    Deposit = 0,
    Income = 1,
    Expense = 2,
    Withdrawal = 5,
}

public sealed record FinanceTransactionDraft(
    TransactionKind Kind,
    string MemberName,
    string Category,
    string DateIso,
    long AmountGil,
    string Details = "");

public enum StorageMode
{
    StandaloneLocal = 0,
    SelfHostedServer = 1,
}

public sealed record SyncResult(bool Success, string Message);

public sealed record ServerAuditRequest(
    [property: JsonPropertyName("actual_gil")] long ActualGil,
    [property: JsonPropertyName("audited_by")] string AuditedBy,
    [property: JsonPropertyName("audit_date")] string AuditDate,
    [property: JsonPropertyName("notes")] string Notes,
    [property: JsonPropertyName("source")] string Source = "plugin");

public sealed record ServerAuditRecordDto(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("audited_at")] string AuditedAt,
    [property: JsonPropertyName("audit_date")] string AuditDate,
    [property: JsonPropertyName("audited_by")] string AuditedBy,
    [property: JsonPropertyName("actual_gil")] long ActualGil,
    [property: JsonPropertyName("expected_gil")] long ExpectedGil,
    [property: JsonPropertyName("variance_gil")] long VarianceGil,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("notes")] string Notes);

public sealed record ServerOverviewDto(
    [property: JsonPropertyName("fc_name")] string FcName,
    [property: JsonPropertyName("world")] string World,
    [property: JsonPropertyName("total_records")] int TotalRecords,
    [property: JsonPropertyName("total_assets_gil")] long TotalAssetsGil,
    [property: JsonPropertyName("chest_balance_gil")] long ChestBalanceGil,
    [property: JsonPropertyName("member_deposits_gil")] long MemberDepositsGil,
    [property: JsonPropertyName("net_operating_gil")] long NetOperatingGil,
    [property: JsonPropertyName("reconciliation_ok")] bool ReconciliationOk,
    [property: JsonPropertyName("latest_audit")] ServerAuditRecordDto? LatestAudit);

public sealed record ServerTransactionRequest(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("scope")] string Scope,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("member_name")] string MemberName,
    [property: JsonPropertyName("amount_gil")] long AmountGil,
    [property: JsonPropertyName("tx_date")] string TxDate,
    [property: JsonPropertyName("details")] string Details,
    [property: JsonPropertyName("source")] string Source = "plugin");

public sealed record ServerDeltaRequest(
    [property: JsonPropertyName("observed_at")] string ObservedAt,
    [property: JsonPropertyName("previous_gil")] long PreviousGil,
    [property: JsonPropertyName("new_gil")] long NewGil,
    [property: JsonPropertyName("delta_gil")] long DeltaGil,
    [property: JsonPropertyName("observed_by")] string ObservedBy,
    [property: JsonPropertyName("note")] string Note);

public sealed record ServerLootDto(
    [property: JsonPropertyName("item_id")] uint ItemId,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("quantity")] int Quantity,
    [property: JsonPropertyName("vendor_price_each")] uint VendorPriceEach,
    [property: JsonPropertyName("is_hq")] bool IsHq);

public sealed record ServerSubmarineDto(
    [property: JsonPropertyName("slot_index")] int SlotIndex,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("rank")] int Rank,
    [property: JsonPropertyName("build_code")] string BuildCode,
    [property: JsonPropertyName("route_code")] string RouteCode,
    [property: JsonPropertyName("return_time_unix")] long ReturnTimeUnix,
    [property: JsonPropertyName("current_exp")] uint CurrentExp,
    [property: JsonPropertyName("next_level_exp")] uint NextLevelExp,
    [property: JsonPropertyName("salvaged_accessories_gil")] long SalvagedAccessoriesGil,
    [property: JsonPropertyName("total_vendor_gil")] long TotalVendorGil,
    [property: JsonPropertyName("last_loot")] IReadOnlyList<ServerLootDto> LastLoot);

public sealed record ServerStockDto(
    [property: JsonPropertyName("chest_mrm")] int ChestMrm,
    [property: JsonPropertyName("bag_mrm")] int BagMrm,
    [property: JsonPropertyName("chest_ceruleum")] int ChestCeruleum,
    [property: JsonPropertyName("bag_ceruleum")] int BagCeruleum,
    [property: JsonPropertyName("fc_credits")] int FcCredits = 0);

public sealed record ServerSubmarineSyncRequest(
    [property: JsonPropertyName("captured_at")] string CapturedAt,
    [property: JsonPropertyName("captured_by")] string CapturedBy,
    [property: JsonPropertyName("fleet")] IReadOnlyList<ServerSubmarineDto> Fleet,
    [property: JsonPropertyName("stock")] ServerStockDto? Stock);

public static class FcProfileKey
{
    public const string Default = "default";

    public static string FromFcId(ulong fcId) => fcId == 0 ? Default : $"fc:{fcId}";

    public static string FileSafeSuffix(string fcKey)
    {
        if (string.IsNullOrWhiteSpace(fcKey) || string.Equals(fcKey, Default, StringComparison.OrdinalIgnoreCase))
            return string.Empty;
        var cleaned = new string(fcKey.Where(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_').ToArray());
        return string.IsNullOrWhiteSpace(cleaned) ? string.Empty : cleaned;
    }
}

public sealed class FcProfileState
{
    public string FcKey { get; set; } = FcProfileKey.Default;
    public FreeCompanyInfo? FcInfo { get; set; }
    public ChestSnapshot? LastChest { get; set; }
    public List<SubmarineSnapshot> CachedSubmarines { get; set; } = [];
    public List<GilDeltaRecord> RecentGilDeltas { get; set; } = [];
    public string ServerUrlOverride { get; set; } = string.Empty;
    public string ServerApiKeyOverride { get; set; } = string.Empty;
    public string ServerFcId { get; set; } = string.Empty;
    public bool EnableWorkshopTracking { get; set; } = true;
}

public sealed record ServerCategoryDto(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("is_workshop_metric")] bool IsWorkshopMetric);

public sealed record ServerWorkspaceDto(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("slug")] string Slug,
    [property: JsonPropertyName("fc_game_id")] string? FcGameId,
    [property: JsonPropertyName("fc_name")] string FcName,
    [property: JsonPropertyName("world")] string World,
    [property: JsonPropertyName("preset")] string Preset);

public sealed record ServerSubmarineSyncResponse(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("fleet_slots_synced")] int FleetSlotsSynced,
    [property: JsonPropertyName("new_voyages")] int NewVoyages,
    [property: JsonPropertyName("stock_snapshot")] bool StockSnapshot);
