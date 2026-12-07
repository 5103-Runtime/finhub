namespace FinHub.Api.Services.Reports;

/// <summary>
/// Provides the filters and generation time shown in a report PDF.
/// </summary>
/// <param name="FromDate">The inclusive start date, if specified.</param>
/// <param name="ToDate">The inclusive end date, if specified.</param>
/// <param name="Search">The description text filter, if specified.</param>
/// <param name="Accounts">The selected accounts and their calculated current balances.</param>
/// <param name="UnusualPurchaseTransactionIds">Transactions flagged by the existing unusual-purchase insights.</param>
/// <param name="GeneratedAt">The UTC time when the report was generated.</param>
public sealed record ReportPdfContext(
    DateOnly? FromDate,
    DateOnly? ToDate,
    string? Search,
    IReadOnlyList<ReportAccountSummary> Accounts,
    IReadOnlySet<Guid> UnusualPurchaseTransactionIds,
    DateTimeOffset GeneratedAt);
