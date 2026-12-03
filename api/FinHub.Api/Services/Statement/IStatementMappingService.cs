using FinHub.Api.Statements.Csv;

namespace FinHub.Api.Services.Statement;

/// <summary>
/// Defines how the statement mappings are loaded.
/// </summary>
public interface IStatementMappingService
{
    /// <summary>
    /// Loads the stored statement mappings into a catalog.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A catalog of the stored mappings that can parse a file.</returns>
    /// <exception cref="InvalidOperationException">Thrown when no stored mapping can parse a file.</exception>
    Task<StatementMappingCatalog> GetCatalogAsync(CancellationToken cancellationToken);
}
