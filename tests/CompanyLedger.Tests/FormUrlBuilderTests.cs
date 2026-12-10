using CompanyLedger.Core;

namespace CompanyLedger.Tests;

public sealed class FormUrlBuilderTests
{
    private static readonly FormFieldMapping Fields = FormFieldMapping.AstrovalianDefaults();

    [Fact]
    public void BuildPrefilledUrl_DepositEncodesVerifiedEntries()
    {
        var url = FormUrlBuilder.BuildPrefilledUrl(
            FormUrlBuilder.DefaultAstrovalianFormUrl,
            Fields,
            new FinanceTransactionDraft(
                TransactionKind.Deposit,
                "nedyaR Sol",
                string.Empty,
                "2026-12-10",
                1_000_000,
                Details: "Monthly dues"));

        Assert.Contains("usp=pp_url", url);
        Assert.Contains("entry.1583294241=Deposit", url);
        Assert.Contains("entry.1244369092=nedyaR%20Sol", url);
        Assert.Contains("entry.867192144=2026-12-10", url);
        Assert.Contains("entry.1296704470=1000000", url);
        Assert.Contains("entry.1391249072=Monthly%20dues", url);
    }

    [Fact]
    public void BuildPrefilledUrl_IncomeSubmarineEncodesSlashSafely()
    {
        var url = FormUrlBuilder.BuildPrefilledUrl(
            string.Empty,
            Fields,
            new FinanceTransactionDraft(
                TransactionKind.Income,
                "nedyaR Sol",
                "Submarine / Workshop",
                "2026-12-10",
                450_000,
                Details: "Salvage batch"));

        Assert.StartsWith(FormUrlBuilder.DefaultAstrovalianFormUrl, url);
        Assert.Contains("entry.1583294241=Company%20income", url);
        Assert.Contains("entry.1402640220=Submarine%20%2F%20Workshop", url);
        Assert.Contains("entry.899157179=450000", url);
    }

    [Fact]
    public void BuildPrefilledUrl_LoanAndRepaymentUseDistinctActionAndDateEntries()
    {
        var loanUrl = FormUrlBuilder.BuildPrefilledUrl(
            FormUrlBuilder.DefaultAstrovalianFormUrl,
            Fields,
            new FinanceTransactionDraft(
                TransactionKind.Loan,
                "Ando Ryuuu",
                string.Empty,
                "2026-12-10",
                2_000_000,
                NoInterestDays: 14,
                Details: "Gear"));

        Assert.Contains("entry.1583294241=Loan%20or%20pay%20off", loanUrl);
        Assert.Contains("entry.565130627=Loan", loanUrl);
        Assert.Contains("entry.18013534=14", loanUrl);
        Assert.Contains("entry.766452404=2000000", loanUrl);

        var repayUrl = FormUrlBuilder.BuildPrefilledUrl(
            FormUrlBuilder.DefaultAstrovalianFormUrl,
            Fields,
            new FinanceTransactionDraft(
                TransactionKind.Repayment,
                "Ando Ryuuu",
                string.Empty,
                "2026-12-20",
                2_000_000,
                Details: "Settled"));

        Assert.Contains("entry.565130627=Repayment", repayUrl);
        Assert.Contains("entry.1123631726=2026-12-20", repayUrl);
        Assert.Contains("entry.1085562939=2000000", repayUrl);
    }

    [Fact]
    public void BuildPrefilledUrl_ExpenseEncodesCategory()
    {
        var url = FormUrlBuilder.BuildPrefilledUrl(
            FormUrlBuilder.DefaultAstrovalianFormUrl,
            Fields,
            new FinanceTransactionDraft(
                TransactionKind.Expense,
                string.Empty,
                "Consumables Buying",
                "2026-12-10",
                1_650_000,
                Details: "1000 MRM"));

        Assert.Contains("entry.1583294241=Company%20Expenses", url);
        Assert.Contains("entry.118052979=Consumables%20Buying", url);
        Assert.Contains("entry.720396922=1650000", url);
    }
}
