using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CompanyLedger.Core;

public sealed record LocalAuditRecord(
    long Id,
    DateTimeOffset AuditedAtUtc,
    string AuditDate,
    string AuditedBy,
    uint ActualGil,
    long ExpectedGil,
    long VarianceGil,
    string Status,
    string Notes);

public sealed record LocalTransactionRecord(
    long Id,
    string TxDate,
    TransactionKind Kind,
    string Scope,
    string Category,
    string MemberName,
    long AmountGil,
    long ChestFlowGil,
    long AssetImpactGil,
    string Details,
    DateTimeOffset CreatedAtUtc);

public sealed record LocalVoyageRecord(
    long Id,
    int SlotIndex,
    string SubmarineName,
    DateTimeOffset CompletedAtUtc,
    uint ReturnTimeUnix,
    string RouteCode,
    long SalvagedAccessoriesGil,
    long TotalVendorGil,
    string DedupeKey,
    IReadOnlyList<VoyageLootItem> Loot);

public sealed record LocalStockSnapshot(
    DateTimeOffset CapturedAtUtc,
    int ChestMrm,
    int BagMrm,
    int ChestCeruleum,
    int BagCeruleum)
{
    public int TotalMrm => ChestMrm + BagMrm;
    public int TotalCeruleum => ChestCeruleum + BagCeruleum;
    public int FullRepairCyclesLeft => TotalMrm / ItemIds.RepairsPerFullCycle;
}

public sealed record LocalObservedDelta(
    long Id,
    DateTimeOffset ObservedAtUtc,
    long PreviousGil,
    long NewGil,
    long DeltaGil,
    string ObservedBy,
    bool Linked);

public sealed record RouteSalvageSummary(
    string RouteCode,
    int Voyages,
    long TotalSalvagedGil,
    long AverageSalvagedGil);

public sealed record LocalFleetStats(
    int TotalVoyages,
    long TotalSalvagedAccessoriesGil,
    long TotalVendorGil,
    long AverageSalvagePerVoyage,
    IReadOnlyList<RouteSalvageSummary> PerRoute);

public sealed record LocalOverviewStats(
    int TotalRecords,
    long TotalAssetsGil,
    long ChestBalanceGil,
    long MemberDepositsGil,
    long OperatingIncomeGil,
    long OperatingExpenseGil,
    long NetOperatingGil,
    long SubCapexGil,
    long SubRevenueGil,
    long SubNetGil,
    LocalAuditRecord? LatestAudit);

public sealed class LocalLedgerData
{
    public int Version { get; set; } = 1;
    public long NextId { get; set; } = 1;
    public List<LocalAuditRecord> Audits { get; set; } = [];
    public List<LocalTransactionRecord> Transactions { get; set; } = [];
    public List<LocalVoyageRecord> Voyages { get; set; } = [];
    public List<LocalStockSnapshot> StockHistory { get; set; } = [];
    public List<LocalObservedDelta> ObservedDeltas { get; set; } = [];
}

/// <summary>
/// Thread-safe standalone PC-local ledger &amp; voyage history store backed by atomic JSON persistence.
/// </summary>
public sealed class LocalLedgerStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly JsonSerializerOptions BackupJsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string? _filePath;
    private readonly Lock _gate = new();
    private LocalLedgerData _data;
    private long _revision = 1;

    public LocalLedgerStore(string? filePath = null)
    {
        _filePath = filePath;
        _data = LoadFromDisk(filePath);
    }

    public long Revision
    {
        get
        {
            lock (_gate)
                return _revision;
        }
    }

    public IReadOnlyList<LocalAuditRecord> GetAudits()
    {
        lock (_gate)
            return [.. _data.Audits];
    }

    public IReadOnlyList<LocalTransactionRecord> GetTransactions()
    {
        lock (_gate)
            return [.. _data.Transactions];
    }

    public IReadOnlyList<LocalVoyageRecord> GetVoyages()
    {
        lock (_gate)
            return [.. _data.Voyages];
    }

    public IReadOnlyList<LocalStockSnapshot> GetStockHistory()
    {
        lock (_gate)
            return [.. _data.StockHistory];
    }

    public IReadOnlyList<LocalObservedDelta> GetObservedDeltas()
    {
        lock (_gate)
            return [.. _data.ObservedDeltas];
    }

    public LocalObservedDelta? RecordObservedDelta(
        long previousGil,
        long newGil,
        string observedBy,
        DateTimeOffset? nowUtc = null)
    {
        var deltaGil = newGil - previousGil;
        if (deltaGil == 0)
            return null;

        var utc = nowUtc ?? DateTimeOffset.UtcNow;
        var actor = string.IsNullOrWhiteSpace(observedBy) ? "Player" : observedBy.Trim();
        lock (_gate)
        {
            var rec = new LocalObservedDelta(
                Id: _data.NextId++,
                ObservedAtUtc: utc,
                PreviousGil: previousGil,
                NewGil: newGil,
                DeltaGil: deltaGil,
                ObservedBy: actor,
                Linked: false);
            _data.ObservedDeltas.Insert(0, rec);
            if (_data.ObservedDeltas.Count > 200)
                _data.ObservedDeltas.RemoveRange(200, _data.ObservedDeltas.Count - 200);
            SaveToDisk();
            return rec;
        }
    }

    public bool MarkDeltaLinked(long id)
    {
        lock (_gate)
        {
            var idx = _data.ObservedDeltas.FindIndex(d => d.Id == id);
            if (idx < 0 || _data.ObservedDeltas[idx].Linked)
                return false;

            _data.ObservedDeltas[idx] = _data.ObservedDeltas[idx] with { Linked = true };
            SaveToDisk();
            return true;
        }
    }

    public long GetMemberDepositBalance(string memberName)
    {
        if (string.IsNullOrWhiteSpace(memberName))
            return 0;

        lock (_gate)
            return Math.Max(0L, GetMemberDepositBalanceUnlocked(memberName.Trim()));
    }

    private long GetMemberDepositBalanceUnlocked(string trimmedMemberName, long excludeTxId = 0)
    {
        long avail = 0;
        foreach (var existing in _data.Transactions)
        {
            if (existing.Id == excludeTxId)
                continue;
            if (!string.Equals(existing.MemberName.Trim(), trimmedMemberName, StringComparison.OrdinalIgnoreCase))
                continue;
            if (existing.Kind == TransactionKind.Deposit) avail += existing.AmountGil;
            else if (existing.Kind == TransactionKind.Withdrawal) avail -= existing.AmountGil;
        }
        return avail;
    }

    public LocalTransactionRecord AddTransaction(
        FinanceTransactionDraft draft,
        DateTimeOffset? nowUtc = null,
        string? scope = null)
    {
        if (draft.AmountGil <= 0)
            throw new ArgumentOutOfRangeException(nameof(draft), "Transaction amount must be positive.");

        var member = draft.MemberName.Trim();
        if (draft.Kind is TransactionKind.Deposit or TransactionKind.Withdrawal &&
            string.IsNullOrEmpty(member))
        {
            throw new ArgumentException("Member name is required for deposit or withdrawal.", nameof(draft));
        }

        var utc = nowUtc ?? DateTimeOffset.UtcNow;
        var dateIso = string.IsNullOrWhiteSpace(draft.DateIso)
            ? utc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : draft.DateIso.Trim();

        var resolvedScope = string.IsNullOrWhiteSpace(scope)
            ? draft.Kind switch
            {
                TransactionKind.Deposit or TransactionKind.Withdrawal => "member_capital",
                _ => "operating",
            }
            : scope.Trim().ToLowerInvariant();

        var (flow, impact) = draft.Kind switch
        {
            TransactionKind.Deposit => (draft.AmountGil, draft.AmountGil),
            TransactionKind.Withdrawal => (-draft.AmountGil, -draft.AmountGil),
            TransactionKind.Income => (draft.AmountGil, draft.AmountGil),
            TransactionKind.Expense => (-draft.AmountGil, -draft.AmountGil),
            _ => throw new ArgumentOutOfRangeException(nameof(draft.Kind)),
        };

        var category = string.IsNullOrWhiteSpace(draft.Category)
            ? draft.Kind switch
            {
                TransactionKind.Deposit => "Member Deposit",
                TransactionKind.Withdrawal => "Member Withdrawal",
                _ => "Others",
            }
            : draft.Category.Trim();

        lock (_gate)
        {
            if (draft.Kind == TransactionKind.Withdrawal)
            {
                var avail = GetMemberDepositBalanceUnlocked(member);
                if (draft.AmountGil > avail)
                {
                    throw new InvalidOperationException(
                        $"{member} has {Math.Max(0, avail):N0} Gil available to withdraw (requested {draft.AmountGil:N0} Gil).");
                }
            }

            var rec = new LocalTransactionRecord(
                Id: _data.NextId++,
                TxDate: dateIso,
                Kind: draft.Kind,
                Scope: resolvedScope,
                Category: category,
                MemberName: member,
                AmountGil: draft.AmountGil,
                ChestFlowGil: flow,
                AssetImpactGil: impact,
                Details: draft.Details.Trim(),
                CreatedAtUtc: utc);

            _data.Transactions.Insert(0, rec);
            SaveToDisk();
            return rec;
        }
    }

    public bool DeleteTransaction(long id)
    {
        lock (_gate)
        {
            var idx = _data.Transactions.FindIndex(t => t.Id == id);
            if (idx < 0)
                return false;

            var target = _data.Transactions[idx];
            if (target.Kind == TransactionKind.Deposit)
            {
                var postBal = GetMemberDepositBalanceUnlocked(target.MemberName.Trim(), excludeTxId: id);
                if (postBal < 0)
                {
                    throw new InvalidOperationException(
                        $"Cannot delete deposit for {target.MemberName}: remaining withdrawn balance would be negative ({postBal:N0} Gil).");
                }
            }

            _data.Transactions.RemoveAt(idx);
            SaveToDisk();
            return true;
        }
    }

    public LocalAuditRecord RecordAudit(
        uint actualGil,
        string auditedBy,
        string? notes = null,
        string? auditDateIso = null,
        DateTimeOffset? nowUtc = null)
    {
        var utc = nowUtc ?? DateTimeOffset.UtcNow;
        var date = string.IsNullOrWhiteSpace(auditDateIso)
            ? utc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : auditDateIso.Trim();
        var actor = string.IsNullOrWhiteSpace(auditedBy) ? "Officer" : auditedBy.Trim();

        lock (_gate)
        {
            var expected = _data.Transactions.Sum(static t => t.ChestFlowGil);
            var variance = (long)actualGil - expected;
            var status = variance == 0 ? "Matched" : "Variance";

            var rec = new LocalAuditRecord(
                Id: _data.NextId++,
                AuditedAtUtc: utc,
                AuditDate: date,
                AuditedBy: actor,
                ActualGil: actualGil,
                ExpectedGil: expected,
                VarianceGil: variance,
                Status: status,
                Notes: (notes ?? string.Empty).Trim());

            _data.Audits.Insert(0, rec);
            if (_data.Audits.Count > 500)
                _data.Audits.RemoveRange(500, _data.Audits.Count - 500);
            SaveToDisk();
            return rec;
        }
    }

    public int RecordSubmarineVoyages(IEnumerable<SubmarineSnapshot> subs, DateTimeOffset? nowUtc = null)
    {
        var utc = nowUtc ?? DateTimeOffset.UtcNow;
        var added = 0;

        lock (_gate)
        {
            var existingKeys = new HashSet<string>(_data.Voyages.Select(static v => v.DedupeKey), StringComparer.Ordinal);
            foreach (var sub in subs)
            {
                if (sub.LastLoot.Count == 0 && sub.SalvagedAccessoriesGil == 0 && sub.TotalVendorGil == 0)
                    continue;

                var key = BuildVoyageDedupeKey(sub);
                if (!existingKeys.Add(key))
                    continue;

                var rec = new LocalVoyageRecord(
                    Id: _data.NextId++,
                    SlotIndex: sub.SlotIndex,
                    SubmarineName: sub.Name,
                    CompletedAtUtc: sub.CapturedAtUtc == default ? utc : sub.CapturedAtUtc,
                    ReturnTimeUnix: sub.ReturnTimeUnix,
                    RouteCode: sub.RouteCode,
                    SalvagedAccessoriesGil: sub.SalvagedAccessoriesGil,
                    TotalVendorGil: sub.TotalVendorGil,
                    DedupeKey: key,
                    Loot: sub.LastLoot.ToList());

                _data.Voyages.Insert(0, rec);
                added++;
            }

            if (_data.Voyages.Count > 1000)
                _data.Voyages.RemoveRange(1000, _data.Voyages.Count - 1000);

            if (added > 0)
                SaveToDisk();
        }

        return added;
    }

    public bool RecordStockIfChanged(ChestSnapshot chest)
    {
        lock (_gate)
        {
            var latest = _data.StockHistory.FirstOrDefault();
            if (latest is not null &&
                latest.ChestMrm == chest.ChestMrmCount &&
                latest.BagMrm == chest.BagMrmCount &&
                latest.ChestCeruleum == chest.ChestCeruleumCount &&
                latest.BagCeruleum == chest.BagCeruleumCount)
            {
                return false;
            }

            _data.StockHistory.Insert(0, new LocalStockSnapshot(
                CapturedAtUtc: chest.CapturedAtUtc,
                ChestMrm: chest.ChestMrmCount,
                BagMrm: chest.BagMrmCount,
                ChestCeruleum: chest.ChestCeruleumCount,
                BagCeruleum: chest.BagCeruleumCount));

            if (_data.StockHistory.Count > 500)
                _data.StockHistory.RemoveRange(500, _data.StockHistory.Count - 500);

            SaveToDisk();
            return true;
        }
    }

    public LocalOverviewStats ComputeOverview()
    {
        lock (_gate)
        {
            long chestBalance = 0;
            long totalAssets = 0;
            long deposits = 0;
            long opIncome = 0;
            long opExpense = 0;
            long subCapex = 0;
            long subRevenue = 0;

            foreach (var tx in _data.Transactions)
            {
                chestBalance += tx.ChestFlowGil;
                totalAssets += tx.AssetImpactGil;

                switch (tx.Kind)
                {
                    case TransactionKind.Deposit:
                        deposits += tx.AmountGil;
                        break;
                    case TransactionKind.Withdrawal:
                        deposits -= tx.AmountGil;
                        break;
                    case TransactionKind.Income:
                        if (!string.Equals(tx.Scope, "pass_through", StringComparison.OrdinalIgnoreCase))
                            opIncome += tx.AmountGil;
                        if (IsWorkshopCategory(tx.Category))
                            subRevenue += tx.AmountGil;
                        break;
                    case TransactionKind.Expense:
                        if (!string.Equals(tx.Scope, "pass_through", StringComparison.OrdinalIgnoreCase))
                            opExpense += tx.AmountGil;
                        if (IsWorkshopCategory(tx.Category))
                            subCapex += tx.AmountGil;
                        break;
                }
            }

            return new LocalOverviewStats(
                TotalRecords: _data.Transactions.Count,
                TotalAssetsGil: totalAssets,
                ChestBalanceGil: chestBalance,
                MemberDepositsGil: deposits,
                OperatingIncomeGil: opIncome,
                OperatingExpenseGil: opExpense,
                NetOperatingGil: opIncome - opExpense,
                SubCapexGil: subCapex,
                SubRevenueGil: subRevenue,
                SubNetGil: subRevenue - subCapex,
                LatestAudit: _data.Audits.FirstOrDefault());
        }
    }

    public LocalFleetStats ComputeFleetStats()
    {
        lock (_gate)
        {
            var count = _data.Voyages.Count;
            var salvageTotal = _data.Voyages.Sum(static v => v.SalvagedAccessoriesGil);
            var vendorTotal = _data.Voyages.Sum(static v => v.TotalVendorGil);
            var avg = count > 0 ? salvageTotal / count : 0;

            var byRoute = _data.Voyages
                .GroupBy(static v => string.IsNullOrWhiteSpace(v.RouteCode) ? "-" : v.RouteCode)
                .Select(static g =>
                {
                    var vc = g.Count();
                    var sum = g.Sum(static x => x.SalvagedAccessoriesGil);
                    return new RouteSalvageSummary(g.Key, vc, sum, vc > 0 ? sum / vc : 0);
                })
                .OrderByDescending(static r => r.TotalSalvagedGil)
                .ToList();

            return new LocalFleetStats(count, salvageTotal, vendorTotal, avg, byRoute);
        }
    }

    public string ExportTransactionsCsv()
    {
        lock (_gate)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Id,Date,Kind,Scope,Category,Member,AmountGil,ChestFlowGil,AssetImpactGil,Details,CreatedAtUtc");
            foreach (var t in _data.Transactions.OrderBy(static x => x.TxDate, StringComparer.Ordinal).ThenBy(static x => x.Id))
            {
                sb.Append(t.Id.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(CsvEscape(t.TxDate)).Append(',')
                    .Append(CsvEscape(t.Kind.ToString())).Append(',')
                    .Append(CsvEscape(t.Scope)).Append(',')
                    .Append(CsvEscape(t.Category)).Append(',')
                    .Append(CsvEscape(t.MemberName)).Append(',')
                    .Append(t.AmountGil.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(t.ChestFlowGil.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(t.AssetImpactGil.ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(CsvEscape(t.Details)).Append(',')
                    .AppendLine(CsvEscape(t.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture)));
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Exports standalone local history as JSON matching CompanyLedger-Server's POST /api/v1/import/local-json schema.
    /// </summary>
    public string ExportBackupJson()
    {
        lock (_gate)
        {
            var payload = new
            {
                Transactions = _data.Transactions.OrderBy(static x => x.TxDate, StringComparer.Ordinal).ThenBy(static x => x.Id).ToList(),
                Audits = _data.Audits.OrderBy(static a => a.AuditedAtUtc).ToList(),
                Voyages = _data.Voyages.OrderBy(static v => v.CompletedAtUtc).ToList(),
                StockHistory = _data.StockHistory.OrderBy(static s => s.CapturedAtUtc).ToList(),
            };
            return JsonSerializer.Serialize(payload, BackupJsonOptions);
        }
    }

    private static bool IsWorkshopCategory(string? category)
    {
        if (string.IsNullOrWhiteSpace(category))
            return false;
        return string.Equals(category, "Submarine / Workshop", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(category, "Submarines / Workshop", StringComparison.OrdinalIgnoreCase);
    }

    private static string BuildVoyageDedupeKey(SubmarineSnapshot sub)
    {
        var lootTokens = sub.LastLoot
            .Select(static l => string.Create(CultureInfo.InvariantCulture, $"{l.ItemId}:{l.Quantity}:{l.IsHq}"))
            .OrderBy(static s => s, StringComparer.Ordinal);

        var raw = string.Join(
            "|",
            string.Create(CultureInfo.InvariantCulture, $"slot:{sub.SlotIndex}"),
            $"name:{sub.Name}",
            string.Create(CultureInfo.InvariantCulture, $"ret:{sub.ReturnTimeUnix}"),
            $"route:{sub.RouteCode}",
            string.Create(CultureInfo.InvariantCulture, $"sal:{sub.SalvagedAccessoriesGil}:{sub.TotalVendorGil}"),
            string.Join(",", lootTokens));

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexStringLower(hash);
    }

    private static string CsvEscape(string? val)
    {
        var s = val ?? string.Empty;
        if (!s.Contains(',') && !s.Contains('"') && !s.Contains('\n') && !s.Contains('\r'))
            return s;
        return $"\"{s.Replace("\"", "\"\"")}\"";
    }

    private static LocalLedgerData LoadFromDisk(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return new LocalLedgerData();

        try
        {
            var json = File.ReadAllText(filePath, Encoding.UTF8);
            var data = JsonSerializer.Deserialize<LocalLedgerData>(json) ?? new LocalLedgerData();
            for (var i = 0; i < data.Transactions.Count; i++)
            {
                var t = data.Transactions[i];
                var rawKind = (int)t.Kind;
                if (rawKind == 3)
                {
                    data.Transactions[i] = t with
                    {
                        Kind = TransactionKind.Expense,
                        Scope = "operating",
                        Category = "Others",
                        ChestFlowGil = -Math.Abs(t.AmountGil),
                        AssetImpactGil = -Math.Abs(t.AmountGil),
                        Details = string.IsNullOrWhiteSpace(t.Details) ? "Legacy Loan" : t.Details,
                    };
                }
                else if (rawKind == 4)
                {
                    data.Transactions[i] = t with
                    {
                        Kind = TransactionKind.Income,
                        Scope = "operating",
                        Category = "Others",
                        ChestFlowGil = Math.Abs(t.AmountGil),
                        AssetImpactGil = Math.Abs(t.AmountGil),
                        Details = string.IsNullOrWhiteSpace(t.Details) ? "Legacy Loan Repayment" : t.Details,
                    };
                }
            }
            return data;
        }
        catch (Exception)
        {
            return new LocalLedgerData();
        }
    }

    private void SaveToDisk()
    {
        _revision++;
        if (string.IsNullOrWhiteSpace(_filePath))
            return;

        var dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var tmp = _filePath + ".tmp";
        var json = JsonSerializer.Serialize(_data, JsonOptions);
        File.WriteAllText(tmp, json, Encoding.UTF8);
        File.Move(tmp, _filePath, overwrite: true);
    }
}
