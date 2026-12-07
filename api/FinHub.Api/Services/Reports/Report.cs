namespace FinHub.Api.Services.Reports;

/// <summary>
/// Represents a report computed from the transactions that match a set of filters.
/// Amounts are never converted between currencies, and transfer legs count toward no total.
/// </summary>
/// <param name="Totals">Income, spending, and net for each currency.</param>
/// <param name="Categories">Income, spending, and net for each category and currency.</param>
/// <param name="Months">Income, spending, and net for each calendar month and currency.</param>
/// <param name="Lines">The matching transactions, oldest first; null when they were not requested.</param>
public sealed record Report(
    IReadOnlyList<ReportTotal> Totals,
    IReadOnlyList<ReportCategoryTotal> Categories,
    IReadOnlyList<ReportMonthTotal> Months,
    IReadOnlyList<ReportLine>? Lines);

/// <summary>
/// Represents the income, spending, and net of one currency.
/// </summary>
/// <param name="Currency">The currency of the amounts.</param>
/// <param name="Income">The sum of the positive amounts.</param>
/// <param name="Spending">The sum of the negative amounts, as a positive number.</param>
/// <param name="Net">Income minus spending.</param>
public sealed record ReportTotal(
    string Currency,
    decimal Income,
    decimal Spending,
    decimal Net);

/// <summary>
/// Represents the income, spending, and net of one category in one currency.
/// </summary>
/// <param name="CategoryId">The category; null for transactions without one.</param>
/// <param name="CategoryName">The category's name; null for transactions without a category.</param>
/// <param name="Currency">The currency of the amounts.</param>
/// <param name="Income">The sum of the positive amounts.</param>
/// <param name="Spending">The sum of the negative amounts, as a positive number.</param>
/// <param name="Net">Income minus spending.</param>
public sealed record ReportCategoryTotal(
    Guid? CategoryId,
    string? CategoryName,
    string Currency,
    decimal Income,
    decimal Spending,
    decimal Net);

/// <summary>
/// Represents the income, spending, and net of one calendar month in one currency.
/// </summary>
/// <param name="Month">The first day of the calendar month.</param>
/// <param name="Currency">The currency of the amounts.</param>
/// <param name="Income">The sum of the positive amounts.</param>
/// <param name="Spending">The sum of the negative amounts, as a positive number.</param>
/// <param name="Net">Income minus spending.</param>
public sealed record ReportMonthTotal(
    DateOnly Month,
    string Currency,
    decimal Income,
    decimal Spending,
    decimal Net);

/// <summary>
/// Represents one transaction in a report, with the names an export needs.
/// </summary>
/// <param name="TransactionId">The transaction identifier.</param>
/// <param name="TransactionDate">The date of the transaction.</param>
/// <param name="AccountId">The account containing the transaction.</param>
/// <param name="AccountName">The display name of the account.</param>
/// <param name="Currency">The currency of the account.</param>
/// <param name="CategoryId">The optional transaction category.</param>
/// <param name="CategoryName">The category's name; null for a transaction without a category.</param>
/// <param name="TransferId">The transfer the transaction is a leg of, if any; such lines count toward no total.</param>
/// <param name="Description">The description of the transaction.</param>
/// <param name="Amount">The signed amount: positive for money in, negative for money out.</param>
public sealed record ReportLine(
    Guid TransactionId,
    DateOnly TransactionDate,
    Guid AccountId,
    string AccountName,
    string Currency,
    Guid? CategoryId,
    string? CategoryName,
    Guid? TransferId,
    string Description,
    decimal Amount);

/// <summary>
/// Represents a calculated current account balance.
/// </summary>
/// <param name="AccountId">The account identifier.</param>
/// <param name="AccountName">The account's display name.</param>
/// <param name="Currency">The account's currency.</param>
/// <param name="CalculatedBalance">The sum of the account's recorded transaction amounts.</param>
public sealed record ReportAccountSummary(
    Guid AccountId,
    string AccountName,
    string Currency,
    decimal CalculatedBalance);

/// <summary>
/// Represents a report line together with the transaction fields that only decide its position.
/// </summary>
/// <param name="Line">The report line.</param>
/// <param name="StatementLine">The line's position on the source statement; null for a manual entry.</param>
/// <param name="CreatedAt">The date and time when the transaction was created.</param>
internal sealed record ReportRow(
    ReportLine Line,
    int? StatementLine,
    DateTime CreatedAt);

/// <summary>
/// Represents the income and spending of one category in one calendar month and currency.
/// Every report total is added up from these.
/// </summary>
/// <param name="Currency">The currency of the amounts.</param>
/// <param name="CategoryId">The category; null for transactions without one.</param>
/// <param name="CategoryName">The category's name; null for transactions without a category.</param>
/// <param name="Month">The first day of the calendar month.</param>
/// <param name="Income">The sum of the positive amounts.</param>
/// <param name="Spending">The sum of the negative amounts, as a positive number.</param>
internal sealed record ReportBucket(
    string Currency,
    Guid? CategoryId,
    string? CategoryName,
    DateOnly Month,
    decimal Income,
    decimal Spending);
