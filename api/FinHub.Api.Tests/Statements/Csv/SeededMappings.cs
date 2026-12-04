namespace FinHub.Api.Tests.Statements.Csv;

/// <summary>
/// The five mappings the statement_mappings migration inserts, for tests that parse without a database.
/// </summary>
internal static class SeededMappings
{
    private static readonly string[] RbcHeader =
        ["Account Type", "Account Number", "Transaction Date", "Cheque Number", "Description 1", "Description 2", "CAD$", "USD$"];

    /// <summary>
    /// Gets the five mappings, in bank and account type order.
    /// </summary>
    public static IReadOnlyList<StatementMapping> All { get; } =
    [
        Rbc("chequing", "Chequing"),
        Rbc("credit_card", "Visa", "MasterCard"),
        Rbc("savings", "Savings"),
        new()
        {
            Bank = "scotiabank",
            AccountType = "chequing",
            Match = ["Filter", "Date", "Description", "Sub-description", "Type of Transaction", "Amount", "Balance"],
            DateColumn = "Date",
            DateFormat = "M/d/yyyy",
            DescriptionColumns = ["Description", "Sub-description"],
            AmountColumn = "Amount",
            Invert = false,
            BalanceColumn = "Balance",
        },
        new()
        {
            Bank = "scotiabank",
            AccountType = "credit_card",
            Match = ["Filter", "Date", "Description", "Sub-description", "Status", "Type of Transaction", "Amount", "Associated card number"],
            DateColumn = "Date",
            DateFormat = "M/d/yyyy",
            DescriptionColumns = ["Description", "Sub-description"],
            AmountColumn = "Amount",
            Invert = true,
            StatusColumn = "Status",
            ImportStatuses = ["posted"],
        },
    ];

    private static StatementMapping Rbc(string accountType, params string[] accountTypeValues) => new()
    {
        Bank = "rbc",
        AccountType = accountType,
        Match = RbcHeader,
        AccountTypeColumn = "Account Type",
        AccountTypeValues = accountTypeValues,
        AccountColumn = "Account Number",
        DateColumn = "Transaction Date",
        DateFormat = "M/d/yyyy",
        DescriptionColumns = ["Description 1", "Description 2"],
        AmountColumn = "CAD$",
        Invert = false,
    };
}
