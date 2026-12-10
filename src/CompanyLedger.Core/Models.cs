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
