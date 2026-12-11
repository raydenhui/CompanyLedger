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
    Deposit,
    Income,
    Expense,
    Loan,
    Repayment,
}

public sealed record FinanceTransactionDraft(
    TransactionKind Kind,
    string MemberName,
    string Category,
    string DateIso,
    long AmountGil,
    int NoInterestDays = 0,
    string Details = "");

public sealed class FormFieldMapping
{
    public string TransactionType { get; set; } = "entry.1583294241";

    public string DepositMember { get; set; } = "entry.1244369092";
    public string DepositDate { get; set; } = "entry.867192144";
    public string DepositAmount { get; set; } = "entry.1296704470";
    public string DepositDetails { get; set; } = "entry.1391249072";

    public string LoanMember { get; set; } = "entry.1374599073";
    public string LoanAction { get; set; } = "entry.565130627";
    public string LoanDate { get; set; } = "entry.1292032107";
    public string LoanNoInterestDays { get; set; } = "entry.18013534";
    public string LoanAmount { get; set; } = "entry.766452404";
    public string LoanDetails { get; set; } = "entry.967681211";

    public string RepayDate { get; set; } = "entry.1123631726";
    public string RepayAmount { get; set; } = "entry.1085562939";
    public string RepayDetails { get; set; } = "entry.449996144";

    public string IncomeCategory { get; set; } = "entry.1402640220";
    public string IncomeDate { get; set; } = "entry.1031294176";
    public string IncomeAmount { get; set; } = "entry.899157179";
    public string IncomeDetails { get; set; } = "entry.1832329072";

    public string ExpenseCategory { get; set; } = "entry.118052979";
    public string ExpenseDate { get; set; } = "entry.404971090";
    public string ExpenseAmount { get; set; } = "entry.720396922";
    public string ExpenseDetails { get; set; } = "entry.37860466";

    public static FormFieldMapping AstrovalianDefaults() => new();
}

public sealed record AppsScriptAuditPayload(
    [property: JsonPropertyName("action")] string Action,
    [property: JsonPropertyName("token")] string Token,
    [property: JsonPropertyName("date")] string Date,
    [property: JsonPropertyName("auditedBy")] string AuditedBy,
    [property: JsonPropertyName("actualGil")] uint ActualGil,
    [property: JsonPropertyName("notes")] string Notes);

public sealed record AppsScriptSubmarineRow(
    [property: JsonPropertyName("slot")] int Slot,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("rank")] byte Rank,
    [property: JsonPropertyName("build")] string Build,
    [property: JsonPropertyName("route")] string Route,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("estGilPerCycle")] long? EstGilPerCycle,
    [property: JsonPropertyName("notes")] string Notes);

public sealed record AppsScriptSubmarinesPayload(
    [property: JsonPropertyName("action")] string Action,
    [property: JsonPropertyName("token")] string Token,
    [property: JsonPropertyName("fleet")] IReadOnlyList<AppsScriptSubmarineRow> Fleet,
    [property: JsonPropertyName("mrmStock")] int MrmStock,
    [property: JsonPropertyName("ceruleumTanks")] int CeruleumTanks,
    [property: JsonPropertyName("checkedDate")] string CheckedDate,
    [property: JsonPropertyName("checkedBy")] string CheckedBy);

public sealed record AppsScriptTransactionPayload(
    [property: JsonPropertyName("action")] string Action,
    [property: JsonPropertyName("token")] string Token,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("member")] string Member,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("date")] string Date,
    [property: JsonPropertyName("amount")] long Amount,
    [property: JsonPropertyName("noInterestDays")] int NoInterestDays,
    [property: JsonPropertyName("details")] string Details);

public enum StorageMode
{
    StandaloneLocal = 0,
    SelfHostedServer = 1,
    GoogleSheetsTemporary = 2,
}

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
    [property: JsonPropertyName("outstanding_loans_gil")] long OutstandingLoansGil,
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
    [property: JsonPropertyName("no_interest_days")] int NoInterestDays,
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

public sealed record ServerSubmarineSyncResponse(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("fleet_slots_synced")] int FleetSlotsSynced,
    [property: JsonPropertyName("new_voyages")] int NewVoyages,
    [property: JsonPropertyName("stock_snapshot")] bool StockSnapshot);
