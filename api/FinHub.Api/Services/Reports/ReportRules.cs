namespace FinHub.Api.Services.Reports;

/// <summary>
/// Orders report lines and adds up report totals.
/// </summary>
internal static class ReportRules
{
    /// <summary>
    /// Builds a report that lists the matching transactions.
    /// </summary>
    /// <param name="rows">The matching transactions, in any order.</param>
    /// <returns>The report, with its lines in report order.</returns>
    internal static Report BuildReport(IEnumerable<ReportRow> rows)
    {
        List<ReportLine> lines = SortLines(rows);

        return BuildSummary(ToBuckets(lines)) with { Lines = lines };
    }

    /// <summary>
    /// Builds a report that carries the totals only.
    /// </summary>
    /// <param name="buckets">The income and spending of each category, month, and currency.</param>
    /// <returns>The report, without lines.</returns>
    internal static Report BuildSummary(IReadOnlyCollection<ReportBucket> buckets) => new(
        BuildTotals(buckets),
        BuildCategoryTotals(buckets),
        BuildMonthTotals(buckets),
        null);

    /// <summary>
    /// Puts transactions in report order: by date, then account name, then statement line,
    /// then manual entries by creation time. The account and transaction IDs break ties, so
    /// accounts that share a name stay apart and the order is the same on every request.
    /// </summary>
    /// <param name="rows">The transactions to order.</param>
    /// <returns>The report lines, in report order.</returns>
    internal static List<ReportLine> SortLines(IEnumerable<ReportRow> rows) =>
        rows
            .OrderBy(row => row.Line.TransactionDate)
            .ThenBy(row => row.Line.AccountName, StringComparer.InvariantCultureIgnoreCase)
            .ThenBy(row => row.Line.AccountId)
            .ThenBy(row => row.StatementLine is null)
            .ThenBy(row => row.StatementLine)
            .ThenBy(row => row.CreatedAt)
            .ThenBy(row => row.Line.TransactionId)
            .Select(row => row.Line)
            .ToList();

    /// <summary>
    /// Adds up the transactions of each category, calendar month, and currency.
    /// Transfer legs are left out: they move money between the user's own accounts.
    /// </summary>
    /// <param name="lines">The matching transactions.</param>
    /// <returns>One bucket per category, month, and currency that has a counted transaction.</returns>
    internal static List<ReportBucket> ToBuckets(IEnumerable<ReportLine> lines) =>
        lines
            .Where(line => line.TransferId is null)
            .GroupBy(line => new
            {
                line.Currency,
                line.CategoryId,
                line.CategoryName,
                Month = new DateOnly(line.TransactionDate.Year, line.TransactionDate.Month, 1)
            })
            .Select(group => new ReportBucket(
                group.Key.Currency,
                group.Key.CategoryId,
                group.Key.CategoryName,
                group.Key.Month,
                group.Sum(line => line.Amount > 0m ? line.Amount : 0m),
                group.Sum(line => line.Amount < 0m ? -line.Amount : 0m)))
            .ToList();

    /// <summary>
    /// Totals each currency.
    /// </summary>
    /// <param name="buckets">The income and spending of each category, month, and currency.</param>
    /// <returns>One total per currency, ordered by currency.</returns>
    internal static List<ReportTotal> BuildTotals(IEnumerable<ReportBucket> buckets) =>
        RollUp(
            buckets,
            bucket => bucket.Currency,
            (currency, income, spending) => new ReportTotal(currency, income, spending, income - spending))
            .OrderBy(total => total.Currency, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// Totals each category and currency.
    /// </summary>
    /// <param name="buckets">The income and spending of each category, month, and currency.</param>
    /// <returns>
    /// One total per category and currency, ordered by category name and then currency,
    /// with transactions without a category last.
    /// </returns>
    internal static List<ReportCategoryTotal> BuildCategoryTotals(IEnumerable<ReportBucket> buckets) =>
        RollUp(
            buckets,
            bucket => (bucket.CategoryId, bucket.CategoryName, bucket.Currency),
            (key, income, spending) => new ReportCategoryTotal(
                key.CategoryId,
                key.CategoryName,
                key.Currency,
                income,
                spending,
                income - spending))
            .OrderBy(total => total.CategoryId is null)
            .ThenBy(total => total.CategoryName, StringComparer.InvariantCultureIgnoreCase)
            .ThenBy(total => total.CategoryId)
            .ThenBy(total => total.Currency, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// Totals each calendar month and currency.
    /// </summary>
    /// <param name="buckets">The income and spending of each category, month, and currency.</param>
    /// <returns>
    /// One total per month and currency, oldest month first; a month without a counted
    /// transaction has no entry.
    /// </returns>
    internal static List<ReportMonthTotal> BuildMonthTotals(IEnumerable<ReportBucket> buckets) =>
        RollUp(
            buckets,
            bucket => (bucket.Month, bucket.Currency),
            (key, income, spending) => new ReportMonthTotal(
                key.Month,
                key.Currency,
                income,
                spending,
                income - spending))
            .OrderBy(total => total.Month)
            .ThenBy(total => total.Currency, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// Adds up the buckets that share a key.
    /// </summary>
    /// <typeparam name="TKey">The type of the key the buckets are grouped by.</typeparam>
    /// <typeparam name="TTotal">The type of total to create for each key.</typeparam>
    /// <param name="buckets">The buckets to add up.</param>
    /// <param name="keySelector">Selects the key of a bucket.</param>
    /// <param name="createTotal">Creates a total from a key, its income, and its spending.</param>
    /// <returns>One total per key.</returns>
    private static IEnumerable<TTotal> RollUp<TKey, TTotal>(
        IEnumerable<ReportBucket> buckets,
        Func<ReportBucket, TKey> keySelector,
        Func<TKey, decimal, decimal, TTotal> createTotal) =>
        buckets
            .GroupBy(keySelector)
            .Select(group => createTotal(
                group.Key,
                group.Sum(bucket => bucket.Income),
                group.Sum(bucket => bucket.Spending)));
}
