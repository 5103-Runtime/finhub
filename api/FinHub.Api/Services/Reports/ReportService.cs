using FinHub.Api.Data;
using FinHub.Api.DTOs.Transaction;
using FinHub.Api.Extensions;
using Microsoft.EntityFrameworkCore;

namespace FinHub.Api.Services.Reports;

/// <summary>
/// Computes a user's reports from their transactions on each request; nothing is stored.
/// </summary>
/// <param name="dbContext">The database context.</param>
public sealed class ReportService(FinHubDbContext dbContext) : IReportService
{
    /// <inheritdoc />
    public async Task<Report> GetReportAsync(
        Guid userId,
        TransactionFilters filters,
        bool includeLines,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filters);

        if (filters.Validate() is (string error, _))
        {
            throw new ArgumentException(error, nameof(filters));
        }

        return includeLines
            ? ReportRules.BuildReport(await ReportRows(userId, filters).ToListAsync(cancellationToken))
            : ReportRules.BuildSummary(await ReportBuckets(userId, filters).ToListAsync(cancellationToken));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ReportAccountSummary>> GetAccountSummariesAsync(
        Guid userId,
        TransactionFilters filters,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filters);

        if (filters.Validate() is (string error, _))
        {
            throw new ArgumentException(error, nameof(filters));
        }

        IQueryable<Models.FinancialAccount> accountQuery = dbContext.FinancialAccounts
            .AsNoTracking()
            .Where(account => account.UserId == userId);
        if (filters.AccountIds.Count > 0)
        {
            accountQuery = accountQuery.Where(account => filters.AccountIds.Contains(account.Id));
        }

        List<Models.FinancialAccount> accounts = await accountQuery
            .OrderBy(account => account.Name)
            .ThenBy(account => account.Id)
            .ToListAsync(cancellationToken);
        if (accounts.Count == 0)
        {
            return [];
        }

        Guid[] accountIds = accounts.Select(account => account.Id).ToArray();
        Dictionary<Guid, decimal> balancesByAccount = await dbContext.Transactions
            .AsNoTracking()
            .Where(transaction => accountIds.Contains(transaction.AccountId))
            .GroupBy(transaction => transaction.AccountId)
            .Select(group => new
            {
                AccountId = group.Key,
                Balance = group.Sum(transaction => transaction.Amount)
            })
            .ToDictionaryAsync(
                summary => summary.AccountId,
                summary => summary.Balance,
                cancellationToken);

        return accounts
            .Select(account => new ReportAccountSummary(
                account.Id,
                account.Name,
                account.Currency,
                balancesByAccount.GetValueOrDefault(account.Id)))
            .ToArray();
    }

    /// <summary>
    /// Selects the user's matching transactions with the names a report line carries.
    /// </summary>
    /// <param name="userId">The owner of the transactions.</param>
    /// <param name="filters">The filters that select the transactions.</param>
    /// <returns>A query for the matching transactions, in no particular order.</returns>
    internal IQueryable<ReportRow> ReportRows(Guid userId, TransactionFilters filters) =>
        from transaction in dbContext.Transactions.AsNoTracking().ApplyFilters(filters)
        join account in dbContext.FinancialAccounts.AsNoTracking()
            on transaction.AccountId equals account.Id
        join category in dbContext.Categories.AsNoTracking()
            on transaction.CategoryId equals (Guid?)category.Id into categories
        from category in categories.DefaultIfEmpty()
        where account.UserId == userId
        select new ReportRow(
            new ReportLine(
                transaction.Id,
                transaction.TransactionDate,
                account.Id,
                account.Name,
                account.Currency,
                transaction.CategoryId,
                category != null ? category.Name : null,
                transaction.TransferId,
                transaction.Description,
                transaction.Amount),
            transaction.StatementLine,
            transaction.CreatedAt);

    /// <summary>
    /// Has the database add up the user's matching transactions, so that a report without
    /// lines loads one row per category, month, and currency instead of every transaction.
    /// </summary>
    /// <param name="userId">The owner of the transactions.</param>
    /// <param name="filters">The filters that select the transactions.</param>
    /// <returns>A query for the income and spending of each category, month, and currency.</returns>
    internal IQueryable<ReportBucket> ReportBuckets(Guid userId, TransactionFilters filters) =>
        from transaction in dbContext.Transactions.AsNoTracking().ApplyFilters(filters)
        join account in dbContext.FinancialAccounts.AsNoTracking()
            on transaction.AccountId equals account.Id
        join category in dbContext.Categories.AsNoTracking()
            on transaction.CategoryId equals (Guid?)category.Id into categories
        from category in categories.DefaultIfEmpty()
        where account.UserId == userId && transaction.TransferId == null
        group transaction.Amount by new
        {
            account.Currency,
            transaction.CategoryId,
            CategoryName = category != null ? category.Name : null,
            transaction.TransactionDate.Year,
            transaction.TransactionDate.Month
        }
        into amounts
        select new ReportBucket(
            amounts.Key.Currency,
            amounts.Key.CategoryId,
            amounts.Key.CategoryName,
            new DateOnly(amounts.Key.Year, amounts.Key.Month, 1),
            amounts.Sum(amount => amount > 0m ? amount : 0m),
            amounts.Sum(amount => amount < 0m ? -amount : 0m));
}
