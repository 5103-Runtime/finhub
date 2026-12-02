namespace FinHub.Api.DTOs.Transaction;

/// <summary>
/// The transaction filters as they arrive in a query string.
/// </summary>
/// <param name="AccountId">Owned accounts to keep; the key may be repeated.</param>
/// <param name="CategoryId">Available categories to keep; the key may be repeated.</param>
/// <param name="Uncategorized">Includes transactions without a category, alone or alongside the listed categories.</param>
/// <param name="FromDate">Inclusive lower bound for the transaction date.</param>
/// <param name="ToDate">Inclusive upper bound for the transaction date.</param>
/// <param name="MinAmount">Inclusive lower bound for the signed amount.</param>
/// <param name="MaxAmount">Inclusive upper bound for the signed amount.</param>
/// <param name="Search">Case-insensitive text searched within the description.</param>
public sealed record TransactionFiltersQuery(
    IReadOnlyList<Guid?>? AccountId,
    IReadOnlyList<Guid?>? CategoryId,
    bool Uncategorized,
    DateOnly? FromDate,
    DateOnly? ToDate,
    decimal? MinAmount,
    decimal? MaxAmount,
    string? Search
)
{
    /// <summary>
    /// Converts the query values to filters. A blank accountId or categoryId value binds
    /// as null and is dropped, and an ID sent more than once is kept once.
    /// </summary>
    /// <returns>The filters.</returns>
    public TransactionFilters ToFilters() => new(
        DistinctIds(AccountId),
        DistinctIds(CategoryId),
        Uncategorized,
        FromDate,
        ToDate,
        MinAmount,
        MaxAmount,
        Search);

    /// <summary>
    /// Drops blank values and repeats from a list of IDs.
    /// </summary>
    private static Guid[] DistinctIds(IReadOnlyList<Guid?>? ids) =>
        [.. (ids ?? []).Where(id => id.HasValue).Select(id => id!.Value).Distinct()];
}
