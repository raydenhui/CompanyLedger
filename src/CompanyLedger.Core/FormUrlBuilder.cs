using System.Globalization;

namespace CompanyLedger.Core;

public static class FormUrlBuilder
{
    public const string DefaultAstrovalianFormUrl =
        "https://docs.google.com/forms/d/e/1FAIpQLSf6QgoiqdnP6IB0s5wYbfrzUO-WR8JypW1wKtFiGlATG6Sy0w/viewform";

    public static string BuildPrefilledUrl(
        string baseFormUrl,
        FormFieldMapping fields,
        FinanceTransactionDraft draft)
    {
        var baseUrl = string.IsNullOrWhiteSpace(baseFormUrl)
            ? DefaultAstrovalianFormUrl
            : baseFormUrl.Trim();

        var sep = baseUrl.Contains('?') ? "&" : "?";
        var pairs = new List<(string Key, string Value)>
        {
            ("usp", "pp_url"),
        };

        var date = string.IsNullOrWhiteSpace(draft.DateIso)
            ? DateTimeOffset.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : draft.DateIso.Trim();
        var amountText = draft.AmountGil.ToString(CultureInfo.InvariantCulture);

        switch (draft.Kind)
        {
            case TransactionKind.Deposit:
                pairs.Add((fields.TransactionType, "Deposit"));
                AddIfNotEmpty(pairs, fields.DepositMember, draft.MemberName);
                pairs.Add((fields.DepositDate, date));
                if (draft.AmountGil > 0) pairs.Add((fields.DepositAmount, amountText));
                AddIfNotEmpty(pairs, fields.DepositDetails, draft.Details);
                break;

            case TransactionKind.Loan:
                pairs.Add((fields.TransactionType, "Loan or pay off"));
                AddIfNotEmpty(pairs, fields.LoanMember, draft.MemberName);
                pairs.Add((fields.LoanAction, "Loan"));
                pairs.Add((fields.LoanDate, date));
                pairs.Add((fields.LoanNoInterestDays, Math.Max(0, draft.NoInterestDays).ToString(CultureInfo.InvariantCulture)));
                if (draft.AmountGil > 0) pairs.Add((fields.LoanAmount, amountText));
                AddIfNotEmpty(pairs, fields.LoanDetails, draft.Details);
                break;

            case TransactionKind.Repayment:
                pairs.Add((fields.TransactionType, "Loan or pay off"));
                AddIfNotEmpty(pairs, fields.LoanMember, draft.MemberName);
                pairs.Add((fields.LoanAction, "Repayment"));
                pairs.Add((fields.RepayDate, date));
                if (draft.AmountGil > 0) pairs.Add((fields.RepayAmount, amountText));
                AddIfNotEmpty(pairs, fields.RepayDetails, draft.Details);
                break;

            case TransactionKind.Income:
                pairs.Add((fields.TransactionType, "Company income"));
                AddIfNotEmpty(pairs, fields.IncomeCategory, draft.Category);
                pairs.Add((fields.IncomeDate, date));
                if (draft.AmountGil > 0) pairs.Add((fields.IncomeAmount, amountText));
                AddIfNotEmpty(pairs, fields.IncomeDetails, draft.Details);
                break;

            case TransactionKind.Expense:
                pairs.Add((fields.TransactionType, "Company Expenses"));
                AddIfNotEmpty(pairs, fields.ExpenseCategory, draft.Category);
                pairs.Add((fields.ExpenseDate, date));
                if (draft.AmountGil > 0) pairs.Add((fields.ExpenseAmount, amountText));
                AddIfNotEmpty(pairs, fields.ExpenseDetails, draft.Details);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(draft.Kind), draft.Kind, "Unsupported transaction kind.");
        }

        var query = string.Join(
            "&",
            pairs.Select(p => $"{Uri.EscapeDataString(p.Key)}={Uri.EscapeDataString(p.Value)}"));

        return $"{baseUrl}{sep}{query}";
    }

    private static void AddIfNotEmpty(List<(string Key, string Value)> pairs, string key, string value)
    {
        if (!string.IsNullOrWhiteSpace(value))
            pairs.Add((key, value.Trim()));
    }
}
