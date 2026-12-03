using FinHub.Api.DTOs.Transaction;
using FinHub.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace FinHub.Api.Extensions;

/// <summary>
/// Narrows transaction queries to the filters a user selected.
/// </summary>
public static class TransactionQueryExtensions
{
    /// <summary>
    /// Applies user-supplied transaction filters to a transaction query.
    /// It does not limit the query to an owner; the caller does that.
    /// </summary>
    /// <param name="query">The transaction query to narrow.</param>
    /// <param name="filters">The filters to apply.</param>
    /// <returns>The query restricted to the matching transactions.</returns>
    public static IQueryable<Transaction> ApplyFilters(
        this IQueryable<Transaction> query,
        TransactionFilters filters)
    {
        if (filters.AccountIds.Count > 0)
        {
            query = query.Where(transaction => filters.AccountIds.Contains(transaction.AccountId));
        }

        if (filters.CategoryIds.Count > 0)
        {
            query = filters.Uncategorized
                ? query.Where(transaction =>
                    transaction.CategoryId == null
                    || filters.CategoryIds.Contains(transaction.CategoryId.Value))
                : query.Where(transaction =>
                    transaction.CategoryId != null
                    && filters.CategoryIds.Contains(transaction.CategoryId.Value));
        }
        else if (filters.Uncategorized)
        {
            query = query.Where(transaction => transaction.CategoryId == null);
        }

        if (filters.FromDate is not null)
        {
            query = query.Where(transaction => transaction.TransactionDate >= filters.FromDate.Value);
        }

        if (filters.ToDate is not null)
        {
            query = query.Where(transaction => transaction.TransactionDate <= filters.ToDate.Value);
        }

        if (filters.MinAmount is not null)
        {
            query = query.Where(transaction => transaction.Amount >= filters.MinAmount.Value);
        }

        if (filters.MaxAmount is not null)
        {
            query = query.Where(transaction => transaction.Amount <= filters.MaxAmount.Value);
        }

        if (!string.IsNullOrWhiteSpace(filters.Search))
        {
            string pattern = $"%{EscapeLikePattern(filters.Search.Trim())}%";
            query = query.Where(transaction =>
                EF.Functions.ILike(transaction.Description, pattern, @"\"));
        }

        return query;
    }

    /// <summary>
    /// Escapes PostgreSQL LIKE wildcards so search input is treated as literal text.
    /// </summary>
    private static string EscapeLikePattern(string value) =>
        value.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
}
