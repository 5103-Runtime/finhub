using FinHub.Api.DTOs.Transaction;

namespace FinHub.Api.Services.Reports;

/// <summary>
/// Defines report operations.
/// </summary>
public interface IReportService
{
    /// <summary>
    /// Builds a report from the user's transactions that match the filters.
    /// </summary>
    /// <param name="userId">The owner of the transactions.</param>
    /// <param name="filters">The filters that select the transactions, as on the transaction list.</param>
    /// <param name="includeLines">Whether the report carries the matching transactions as well as the totals.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <exception cref="ArgumentException">The filters fail <see cref="TransactionFilters.Validate"/>.</exception>
    /// <returns>
    /// The totals of the matching transactions, and the transactions themselves, oldest first, when requested.
    /// </returns>
    Task<Report> GetReportAsync(
        Guid userId,
        TransactionFilters filters,
        bool includeLines,
        CancellationToken cancellationToken);
}
