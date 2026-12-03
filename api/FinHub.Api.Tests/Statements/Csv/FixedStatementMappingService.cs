using FinHub.Api.Services.Statement;

namespace FinHub.Api.Tests.Statements.Csv;

/// <summary>
/// Supplies a fixed catalog in place of the one loaded from the database.
/// </summary>
/// <param name="catalog">The catalog to return.</param>
internal sealed class FixedStatementMappingService(StatementMappingCatalog catalog) : IStatementMappingService
{
    /// <inheritdoc />
    public Task<StatementMappingCatalog> GetCatalogAsync(CancellationToken cancellationToken) => Task.FromResult(catalog);
}
