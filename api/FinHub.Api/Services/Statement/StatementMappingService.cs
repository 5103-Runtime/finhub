using FinHub.Api.Data;
using FinHub.Api.Statements.Csv;
using Microsoft.EntityFrameworkCore;

namespace FinHub.Api.Services.Statement;

/// <summary>
/// Loads the statement mappings from the database.
/// </summary>
/// <param name="dbContext">The database context.</param>
/// <param name="logger">The logger.</param>
public sealed class StatementMappingService(FinHubDbContext dbContext, ILogger<StatementMappingService> logger)
    : IStatementMappingService
{
    /// <inheritdoc />
    public async Task<StatementMappingCatalog> GetCatalogAsync(CancellationToken cancellationToken)
    {
        List<StatementMapping> mappings = await dbContext.StatementMappings
            .AsNoTracking()
            .OrderBy(mapping => mapping.Bank)
            .ThenBy(mapping => mapping.AccountType)
            .ToListAsync(cancellationToken);

        StatementMappingCatalog catalog = new(mappings);
        foreach (string problem in catalog.Problems)
        {
            logger.LogWarning("A stored statement mapping has a problem: {Problem}", problem);
        }

        if (catalog.Mappings.Count == 0)
        {
            throw new InvalidOperationException("No usable statement mapping is stored.");
        }

        return catalog;
    }
}
