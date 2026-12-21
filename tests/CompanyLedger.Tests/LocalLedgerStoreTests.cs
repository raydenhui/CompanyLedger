using CompanyLedger.Core;

namespace CompanyLedger.Tests;

public sealed class LocalLedgerStoreTests
{
    [Fact]
    public void AddTransactionAndRecordAudit_ComputesExpectedChestBalanceAndVariance()
    {
        var tempPath = Path.Combine(Path.GetTempPath(), $"cl-test-{Guid.NewGuid():N}.json");
        try
        {
            var store = new LocalLedgerStore(tempPath);
            store.AddTransaction(new FinanceTransactionDraft(
                TransactionKind.Deposit, "Tataru Taru", string.Empty, "2026-12-01", 10_000_000, Details: "Seed"));
            store.AddTransaction(new FinanceTransactionDraft(
                TransactionKind.Expense, string.Empty, "Submarine / Workshop", "2026-12-02", 2_000_000, Details: "Parts"));
            store.AddTransaction(new FinanceTransactionDraft(
                TransactionKind.Expense, string.Empty, "Others", "2026-12-03", 1_000_000, Details: "Event prize"));

            var overview = store.ComputeOverview();
            Assert.Equal(3, overview.TotalRecords);
            Assert.Equal(10_000_000, overview.MemberDepositsGil);
            Assert.Equal(7_000_000, overview.ChestBalanceGil);
            Assert.Equal(7_000_000, overview.TotalAssetsGil);
            Assert.Equal(2_000_000, overview.SubCapexGil);

            var matched = store.RecordAudit(7_000_000, "Tataru Taru", "Clean");
            Assert.Equal("Matched", matched.Status);
            Assert.Equal(0, matched.VarianceGil);

            var variance = store.RecordAudit(7_450_000, "Tataru Taru", "Unlogged salvage");
            Assert.Equal("Variance", variance.Status);
            Assert.Equal(450_000, variance.VarianceGil);

            // Reload from disk to confirm atomic persistence
            var reloaded = new LocalLedgerStore(tempPath);
            Assert.Equal(3, reloaded.GetTransactions().Count);
            Assert.Equal(2, reloaded.GetAudits().Count);
            var csv = reloaded.ExportTransactionsCsv();
            Assert.Contains("Submarine / Workshop", csv);
            Assert.Contains("Event prize", csv);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
            if (File.Exists(tempPath + ".tmp")) File.Delete(tempPath + ".tmp");
        }
    }

    [Fact]
    public void RecordSubmarineVoyages_DeduplicatesRepeatedSnapshotsAndAggregatesRoutes()
    {
        var store = new LocalLedgerStore();
        var sub1 = new SubmarineSnapshot(
            SlotIndex: 1,
            Name: "Nebula",
            Rank: 120,
            BuildCode: "W+S+C+C+",
            RouteCode: "JORZ",
            ReturnTimeUnix: 1_800_000_000,
            CurrentExp: 100,
            NextLevelExp: 200,
            SalvagedAccessoriesGil: 450_000,
            TotalVendorGil: 452_000,
            LastLoot: [new VoyageLootItem(22501, "Salvaged Ring", 50, 9000, false)],
            CapturedAtUtc: DateTimeOffset.UtcNow);

        Assert.Equal(1, store.RecordSubmarineVoyages([sub1]));
        Assert.Equal(0, store.RecordSubmarineVoyages([sub1])); // Re-entering workshop must not duplicate

        var sub2 = sub1 with { ReturnTimeUnix = 1_800_060_000, SalvagedAccessoriesGil = 350_000 };
        Assert.Equal(1, store.RecordSubmarineVoyages([sub2]));

        var stats = store.ComputeFleetStats();
        Assert.Equal(2, stats.TotalVoyages);
        Assert.Equal(800_000, stats.TotalSalvagedAccessoriesGil);
        Assert.Equal(400_000, stats.AverageSalvagePerVoyage);
        Assert.Single(stats.PerRoute);
        Assert.Equal("JORZ", stats.PerRoute[0].RouteCode);
    }

    [Fact]
    public void RecordStockIfChanged_AppendsOnlyWhenCountsChange()
    {
        var store = new LocalLedgerStore();
        var s1 = new ChestSnapshot(100, 400, 80, 900, 99, DateTimeOffset.UtcNow);
        var s2 = new ChestSnapshot(200, 400, 80, 900, 99, DateTimeOffset.UtcNow.AddMinutes(5));
        var s3 = new ChestSnapshot(200, 376, 80, 900, 99, DateTimeOffset.UtcNow.AddMinutes(10));

        Assert.True(store.RecordStockIfChanged(s1));
        Assert.False(store.RecordStockIfChanged(s2));
        Assert.True(store.RecordStockIfChanged(s3));
        Assert.Equal(2, store.GetStockHistory().Count);
    }

    [Fact]
    public void RecordObservedDeltaAndExportBackupJson_TracksUnlinkedDeltasAndExportsServerSchema()
    {
        var store = new LocalLedgerStore();
        Assert.Null(store.RecordObservedDelta(1_000_000, 1_000_000, "Tataru"));

        var d1 = store.RecordObservedDelta(1_000_000, 1_450_000, "Tataru");
        Assert.NotNull(d1);
        Assert.Equal(450_000, d1!.DeltaGil);
        Assert.False(d1.Linked);
        Assert.True(store.MarkDeltaLinked(d1.Id));
        Assert.True(store.GetObservedDeltas()[0].Linked);

        store.AddTransaction(new FinanceTransactionDraft(
            TransactionKind.Deposit, "Tataru Taru", string.Empty, "2026-12-13", 1_000_000, Details: "Backup test"));
        store.RecordAudit(1_000_000, "Tataru Taru", "Clean");

        var backupJson = store.ExportBackupJson();
        using var doc = System.Text.Json.JsonDocument.Parse(backupJson);
        Assert.True(doc.RootElement.TryGetProperty("Transactions", out var txs));
        Assert.Equal("Deposit", txs[0].GetProperty("Kind").GetString());
        Assert.True(doc.RootElement.TryGetProperty("Audits", out var audits));
        Assert.Equal(1, audits.GetArrayLength());
        Assert.True(doc.RootElement.TryGetProperty("Voyages", out _));
        Assert.True(doc.RootElement.TryGetProperty("StockHistory", out _));
    }

    [Fact]
    public void AddTransaction_WithdrawalReducesNetDepositsAndBlocksOverdraft()
    {
        var store = new LocalLedgerStore();
        store.AddTransaction(new FinanceTransactionDraft(
            TransactionKind.Deposit, "Krile Baldesion", string.Empty, "2026-12-01", 1_000_000, Details: "Bank deposit"));

        var wd = store.AddTransaction(new FinanceTransactionDraft(
            TransactionKind.Withdrawal, "Krile Baldesion", string.Empty, "2026-12-02", 400_000, Details: "Craft gear"));
        Assert.Equal("member_capital", wd.Scope);
        Assert.Equal("Member Withdrawal", wd.Category);
        Assert.Equal(-400_000, wd.ChestFlowGil);
        Assert.Equal(-400_000, wd.AssetImpactGil);

        var overview = store.ComputeOverview();
        Assert.Equal(600_000, overview.MemberDepositsGil);
        Assert.Equal(600_000, overview.ChestBalanceGil);
        Assert.Equal(600_000, overview.TotalAssetsGil);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            store.AddTransaction(new FinanceTransactionDraft(
                TransactionKind.Withdrawal, "Krile Baldesion", string.Empty, "2026-12-03", 700_000)));
        Assert.Contains("600,000", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("loan", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DeleteTransaction_BlocksDeletingDepositWhenWithdrawnExceedsRemaining()
    {
        var store = new LocalLedgerStore();
        var dep = store.AddTransaction(new FinanceTransactionDraft(
            TransactionKind.Deposit, "Tataru Taru", string.Empty, "2026-12-01", 500_000));
        Assert.Equal(500_000, store.GetMemberDepositBalance("tataru taru"));

        // Overdraft with mixed casing & whitespace must be blocked
        Assert.Throws<InvalidOperationException>(() =>
            store.AddTransaction(new FinanceTransactionDraft(
                TransactionKind.Withdrawal, " tataru taru ", string.Empty, "2026-12-02", 500_001)));

        // Exact deposit balance withdrawal succeeds and leaves 0 available
        var wd = store.AddTransaction(new FinanceTransactionDraft(
            TransactionKind.Withdrawal, "tataru taru", string.Empty, "2026-12-02", 500_000));
        Assert.Equal(0, store.GetMemberDepositBalance("Tataru Taru"));

        // Even 1 Gil withdrawal now fails
        Assert.Throws<InvalidOperationException>(() =>
            store.AddTransaction(new FinanceTransactionDraft(
                TransactionKind.Withdrawal, "Tataru Taru", string.Empty, "2026-12-03", 1)));

        // Deleting the backing deposit is blocked while withdrawal exists
        Assert.Throws<InvalidOperationException>(() => store.DeleteTransaction(dep.Id));

        // Deleting the withdrawal first allows deleting the deposit cleanly
        Assert.True(store.DeleteTransaction(wd.Id));
        Assert.True(store.DeleteTransaction(dep.Id));
    }

    [Fact]
    public void LoadFromDisk_ConvertsLegacyLoanAndRepaymentKindsToOperatingExpenseAndIncome()
    {
        var tempPath = Path.Combine(Path.GetTempPath(), $"cl-legacy-{Guid.NewGuid():N}.json");
        try
        {
            const string legacyJson = """
            {
              "Version": 1,
              "NextId": 3,
              "Transactions": [
                {"Id": 1, "TxDate": "2026-01-01", "Kind": 3, "Scope": "pass_through", "Category": "Loan Issued", "MemberName": "Tataru Taru", "AmountGil": 500000, "ChestFlowGil": -500000, "AssetImpactGil": 0, "Details": "", "CreatedAtUtc": "2026-01-01T00:00:00Z"},
                {"Id": 2, "TxDate": "2026-01-02", "Kind": 4, "Scope": "pass_through", "Category": "Loan Repayment", "MemberName": "Tataru Taru", "AmountGil": 500000, "ChestFlowGil": 500000, "AssetImpactGil": 0, "Details": "", "CreatedAtUtc": "2026-01-02T00:00:00Z"}
              ]
            }
            """;
            File.WriteAllText(tempPath, legacyJson);

            var store = new LocalLedgerStore(tempPath);
            var txs = store.GetTransactions();
            Assert.Equal(2, txs.Count);
            Assert.Equal(TransactionKind.Expense, txs[0].Kind);
            Assert.Equal("operating", txs[0].Scope);
            Assert.Equal(-500_000, txs[0].AssetImpactGil);
            Assert.Equal("Legacy Loan", txs[0].Details);
            Assert.Equal(TransactionKind.Income, txs[1].Kind);
            Assert.Equal("operating", txs[1].Scope);
            Assert.Equal(500_000, txs[1].AssetImpactGil);
            Assert.Equal("Legacy Loan Repayment", txs[1].Details);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }
}
