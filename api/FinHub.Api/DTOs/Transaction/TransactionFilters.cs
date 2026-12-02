namespace FinHub.Api.DTOs.Transaction;

/// <summary>
/// Filters that select a user's transactions, for the transaction list and for reports.
/// </summary>
/// <param name="AccountIds">Restricts results to these accounts; empty for every account.</param>
/// <param name="CategoryIds">Restricts results to these categories; empty for every category.</param>
/// <param name="Uncategorized">Includes transactions without a category, alone or alongside the listed categories.</param>
/// <param name="FromDate">Inclusive lower bound for the transaction date.</param>
/// <param name="ToDate">Inclusive upper bound for the transaction date.</param>
/// <param name="MinAmount">Inclusive lower bound for the signed amount.</param>
/// <param name="MaxAmount">Inclusive upper bound for the signed amount.</param>
/// <param name="Search">Case-insensitive text searched within the description.</param>
public sealed record TransactionFilters(
    IReadOnlyList<Guid> AccountIds,
    IReadOnlyList<Guid> CategoryIds,
    bool Uncategorized,
    DateOnly? FromDate,
    DateOnly? ToDate,
    decimal? MinAmount,
    decimal? MaxAmount,
    string? Search
)
{
    /// <summary>
    /// The most account IDs, and the most category IDs, the filters may list.
    /// </summary>
    public const int MaximumIds = 50;

    /// <summary>
    /// The most characters the search text may have.
    /// </summary>
    public const int MaximumSearchLength = 100;

    /// <summary>
    /// Gets filters that select every transaction.
    /// </summary>
    public static TransactionFilters None { get; } = new([], [], false, null, null, null, null, null);

    /// <summary>
    /// Checks the combinations and limits of the filters.
    /// </summary>
    /// <returns>The error message and its code, or null when the filters are valid.</returns>
    public (string Error, string ErrorCode)? Validate()
    {
        if (FromDate is not null
            && ToDate is not null
            && FromDate > ToDate)
        {
            return ("The fromDate must be on or before the toDate.", "invalid_date_range");
        }

        if (MinAmount is not null
            && MaxAmount is not null
            && MinAmount > MaxAmount)
        {
            return ("The minAmount must be less than or equal to the maxAmount.", "invalid_amount_range");
        }

        if (AccountIds.Count > MaximumIds || CategoryIds.Count > MaximumIds)
        {
            return (
                $"The accountId and categoryId filters can each list at most {MaximumIds} IDs.",
                "too_many_filter_ids");
        }

        if (Search?.Trim().Length > MaximumSearchLength)
        {
            return (
                $"The search filter must be {MaximumSearchLength} characters or less.",
                "search_too_long");
        }

        return null;
    }
}
