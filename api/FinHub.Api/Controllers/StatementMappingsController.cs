using System.Data;
using FinHub.Api.Data;
using FinHub.Api.DTOs.Admin;
using FinHub.Api.Services;
using FinHub.Api.Statements.Csv;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace FinHub.Api.Controllers;

/// <summary>
/// Provides administrator-only CRUD operations for statement mappings.
/// </summary>
/// <param name="dbContext">The database context.</param>
/// <param name="authClient">The authentication client.</param>
[ApiController]
[Route("api/admin/statement-mappings")]
public sealed class StatementMappingsController(
    FinHubDbContext dbContext,
    SupabaseAuthClient authClient) : AuthenticatedControllerBase(authClient)
{
    /// <summary>
    /// Lists every stored statement mapping.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The mappings ordered by bank and account type.</returns>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<StatementMappingResponse>>> List(
        CancellationToken cancellationToken)
    {
        (Guid? _, ActionResult? failure) =
            await ResolveAdministratorAsync(dbContext, cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        List<StatementMappingResponse> mappings = await dbContext.StatementMappings
            .AsNoTracking()
            .OrderBy(mapping => mapping.Bank)
            .ThenBy(mapping => mapping.AccountType)
            .Select(mapping => ToResponse(mapping))
            .ToListAsync(cancellationToken);

        return Ok(mappings);
    }

    /// <summary>
    /// Creates a statement mapping.
    /// </summary>
    /// <param name="request">The mapping to create.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The created mapping.</returns>
    [HttpPost]
    public async Task<ActionResult<StatementMappingResponse>> Create(
        [FromBody] StatementMappingRequest request,
        CancellationToken cancellationToken)
    {
        (Guid? _, ActionResult? failure) =
            await ResolveAdministratorAsync(dbContext, cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        if (!TryToMapping(request, out StatementMapping? mapping))
        {
            return InvalidMapping("A required statement mapping field is missing.");
        }

        await using IDbContextTransaction? transaction =
            await BeginWriteTransactionAsync(cancellationToken);
        try
        {
            if (await dbContext.StatementMappings.AnyAsync(
                existing => existing.Bank == mapping!.Bank && existing.AccountType == mapping.AccountType,
                cancellationToken))
            {
                await RollbackAsync(transaction, cancellationToken);
                return MappingConflict("A mapping for this bank and account type already exists.");
            }

            BadRequestObjectResult? validationError = await ValidateAgainstStoredMappings(
                mapping!, null, cancellationToken);
            if (validationError is not null)
            {
                await RollbackAsync(transaction, cancellationToken);
                return validationError;
            }

            dbContext.StatementMappings.Add(mapping!);
            await dbContext.SaveChangesAsync(cancellationToken);
            await CommitAsync(transaction, cancellationToken);

            return StatusCode(StatusCodes.Status201Created, ToResponse(mapping!));
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            await RollbackAsync(transaction, cancellationToken);
            return MappingConflict("A mapping for this bank and account type already exists.");
        }
        catch (DbUpdateException exception) when (IsSerializationFailure(exception))
        {
            await RollbackAsync(transaction, cancellationToken);
            return MappingWriteConflict();
        }
        catch (PostgresException exception) when (
            exception.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            await RollbackAsync(transaction, cancellationToken);
            return MappingConflict("A mapping for this bank and account type already exists.");
        }
        catch (PostgresException exception) when (exception.SqlState == "40001")
        {
            await RollbackAsync(transaction, cancellationToken);
            return MappingWriteConflict();
        }
    }

    /// <summary>
    /// Updates a statement mapping identified by its bank and account type.
    /// </summary>
    /// <param name="bank">The current bank identifier.</param>
    /// <param name="accountType">The current account type.</param>
    /// <param name="request">The replacement mapping.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated mapping.</returns>
    [HttpPut("{bank}/{accountType}")]
    public async Task<ActionResult<StatementMappingResponse>> Update(
        string bank,
        string accountType,
        [FromBody] StatementMappingRequest request,
        CancellationToken cancellationToken)
    {
        (Guid? _, ActionResult? failure) =
            await ResolveAdministratorAsync(dbContext, cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        if (!TryToMapping(request, out StatementMapping? mapping))
        {
            return InvalidMapping("A required statement mapping field is missing.");
        }

        await using IDbContextTransaction? transaction =
            await BeginWriteTransactionAsync(cancellationToken);
        try
        {
            StatementMapping? existing = await dbContext.StatementMappings
                .SingleOrDefaultAsync(
                    candidate => candidate.Bank == bank && candidate.AccountType == accountType,
                    cancellationToken);
            if (existing is null)
            {
                await RollbackAsync(transaction, cancellationToken);
                return MappingNotFound();
            }

            if ((mapping!.Bank != existing.Bank || mapping.AccountType != existing.AccountType)
                && await dbContext.StatementMappings.AnyAsync(
                    candidate => candidate.Bank == mapping.Bank && candidate.AccountType == mapping.AccountType,
                    cancellationToken))
            {
                await RollbackAsync(transaction, cancellationToken);
                return MappingConflict("A mapping for the replacement bank and account type already exists.");
            }

            BadRequestObjectResult? validationError = await ValidateAgainstStoredMappings(
                mapping, existing, cancellationToken);
            if (validationError is not null)
            {
                await RollbackAsync(transaction, cancellationToken);
                return validationError;
            }

            if (mapping.Bank == existing.Bank && mapping.AccountType == existing.AccountType)
            {
                dbContext.Entry(existing).CurrentValues.SetValues(mapping);
            }
            else
            {
                dbContext.StatementMappings.Remove(existing);
                dbContext.StatementMappings.Add(mapping);
            }
            await dbContext.SaveChangesAsync(cancellationToken);
            await CommitAsync(transaction, cancellationToken);

            return Ok(ToResponse(mapping));
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            await RollbackAsync(transaction, cancellationToken);
            return MappingConflict("A mapping for the replacement bank and account type already exists.");
        }
        catch (DbUpdateException exception) when (IsSerializationFailure(exception))
        {
            await RollbackAsync(transaction, cancellationToken);
            return MappingWriteConflict();
        }
        catch (PostgresException exception) when (
            exception.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            await RollbackAsync(transaction, cancellationToken);
            return MappingConflict("A mapping for the replacement bank and account type already exists.");
        }
        catch (PostgresException exception) when (exception.SqlState == "40001")
        {
            await RollbackAsync(transaction, cancellationToken);
            return MappingWriteConflict();
        }
    }

    /// <summary>
    /// Deletes a statement mapping identified by its bank and account type.
    /// </summary>
    /// <param name="bank">The bank identifier.</param>
    /// <param name="accountType">The account type.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>No content when the mapping is deleted.</returns>
    [HttpDelete("{bank}/{accountType}")]
    public async Task<IActionResult> Delete(
        string bank,
        string accountType,
        CancellationToken cancellationToken)
    {
        (Guid? _, ActionResult? failure) =
            await ResolveAdministratorAsync(dbContext, cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        await using IDbContextTransaction? transaction =
            await BeginWriteTransactionAsync(cancellationToken);
        try
        {
            StatementMapping? existing = await dbContext.StatementMappings
                .SingleOrDefaultAsync(
                    mapping => mapping.Bank == bank && mapping.AccountType == accountType,
                    cancellationToken);
            if (existing is null)
            {
                await RollbackAsync(transaction, cancellationToken);
                return MappingNotFound();
            }

            dbContext.StatementMappings.Remove(existing);
            await dbContext.SaveChangesAsync(cancellationToken);
            await CommitAsync(transaction, cancellationToken);
            return NoContent();
        }
        catch (DbUpdateException exception) when (IsSerializationFailure(exception))
        {
            await RollbackAsync(transaction, cancellationToken);
            return MappingWriteConflict();
        }
        catch (PostgresException exception) when (exception.SqlState == "40001")
        {
            await RollbackAsync(transaction, cancellationToken);
            return MappingWriteConflict();
        }
    }

    /// <summary>
    /// Converts a mapping to its administrator response.
    /// </summary>
    /// <param name="mapping">The mapping to convert.</param>
    /// <returns>The administrator response.</returns>
    private static StatementMappingResponse ToResponse(StatementMapping mapping) => new(
        mapping.Bank,
        mapping.AccountType,
        mapping.Match,
        mapping.AccountTypeColumn,
        mapping.AccountTypeValues,
        mapping.AccountColumn,
        mapping.DateColumn,
        mapping.DateFormat,
        mapping.DescriptionColumns,
        mapping.AmountColumn,
        mapping.Invert,
        mapping.BalanceColumn,
        mapping.StatusColumn,
        mapping.ImportStatuses);

    /// <summary>
    /// Converts a request to a mapping after checking required fields.
    /// </summary>
    /// <param name="request">The request to convert.</param>
    /// <param name="mapping">The converted mapping, or null.</param>
    /// <returns>True when every required field is present.</returns>
    private static bool TryToMapping(
        StatementMappingRequest request,
        out StatementMapping? mapping)
    {
        if (request.Bank is null
            || request.AccountType is null
            || request.Match is null
            || request.DateColumn is null
            || request.DateFormat is null
            || request.DescriptionColumns is null
            || request.AmountColumn is null
            || request.Invert is null)
        {
            mapping = null;
            return false;
        }

        mapping = new StatementMapping
        {
            Bank = request.Bank,
            AccountType = request.AccountType,
            Match = request.Match,
            AccountTypeColumn = request.AccountTypeColumn,
            AccountTypeValues = request.AccountTypeValues,
            AccountColumn = request.AccountColumn,
            DateColumn = request.DateColumn,
            DateFormat = request.DateFormat,
            DescriptionColumns = request.DescriptionColumns,
            AmountColumn = request.AmountColumn,
            Invert = request.Invert.Value,
            BalanceColumn = request.BalanceColumn,
            StatusColumn = request.StatusColumn,
            ImportStatuses = request.ImportStatuses,
        };
        return true;
    }

    /// <summary>
    /// Validates a candidate against its own rules and conflicts with stored mappings.
    /// </summary>
    /// <param name="candidate">The candidate mapping.</param>
    /// <param name="existing">The mapping being replaced, or null.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A bad request response for a validation problem, otherwise null.</returns>
    private async Task<BadRequestObjectResult?> ValidateAgainstStoredMappings(
        StatementMapping candidate,
        StatementMapping? existing,
        CancellationToken cancellationToken)
    {
        string? problem = StatementMappingCatalog.ValidateMapping(candidate);
        if (problem is not null)
        {
            return InvalidMapping(problem);
        }

        List<StatementMapping> mappings = await dbContext.StatementMappings
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        if (existing is not null)
        {
            mappings.RemoveAll(mapping =>
                mapping.Bank == existing.Bank && mapping.AccountType == existing.AccountType);
        }
        mappings.Add(candidate);

        string? conflict = new StatementMappingCatalog(mappings).Problems
            .FirstOrDefault(item => item.Contains(candidate.Name, StringComparison.Ordinal));
        return conflict is null ? null : InvalidMapping(conflict);
    }

    /// <summary>
    /// Creates the response for an invalid mapping.
    /// </summary>
    /// <param name="message">The validation message.</param>
    /// <returns>A bad request response.</returns>
    private static BadRequestObjectResult InvalidMapping(string message) => new(new
    {
        error = message,
        errorCode = "invalid_mapping"
    });

    /// <summary>
    /// Creates the response for a mapping key conflict.
    /// </summary>
    /// <param name="message">The conflict message.</param>
    /// <returns>A conflict response.</returns>
    private static ConflictObjectResult MappingConflict(string message) => new(new
    {
        error = message,
        errorCode = "mapping_conflict"
    });

    /// <summary>
    /// Creates the response returned when concurrent mapping writes cannot be serialized.
    /// </summary>
    /// <returns>A conflict response.</returns>
    private static ConflictObjectResult MappingWriteConflict() => new(new
    {
        error = "The statement mappings changed concurrently. Please retry.",
        errorCode = "statement_mapping_write_conflict"
    });

    /// <summary>
    /// Begins a serializable transaction for relational databases.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The transaction, or null for providers that do not support transactions.</returns>
    private async Task<IDbContextTransaction?> BeginWriteTransactionAsync(
        CancellationToken cancellationToken) =>
        dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken)
            : null;

    /// <summary>
    /// Rolls back a transaction when it exists.
    /// </summary>
    /// <param name="transaction">The transaction, or null.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    private static async Task RollbackAsync(
        IDbContextTransaction? transaction,
        CancellationToken cancellationToken)
    {
        if (transaction is not null)
        {
            await transaction.RollbackAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Commits a transaction when it exists.
    /// </summary>
    /// <param name="transaction">The transaction, or null.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    private static async Task CommitAsync(
        IDbContextTransaction? transaction,
        CancellationToken cancellationToken)
    {
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Creates the response for an unknown mapping.
    /// </summary>
    /// <returns>A not-found response.</returns>
    private NotFoundObjectResult MappingNotFound() => NotFound(new
    {
        error = "The statement mapping could not be found.",
        errorCode = "statement_mapping_not_found"
    });

    /// <summary>
    /// Determines whether the database exception is a unique constraint violation.
    /// </summary>
    /// <param name="exception">The database update exception.</param>
    /// <returns>True if the exception is a PostgreSQL unique violation.</returns>
    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation
        };

    /// <summary>
    /// Determines whether the database exception is a PostgreSQL serialization failure.
    /// </summary>
    /// <param name="exception">The database update exception.</param>
    /// <returns>True if the exception is a serialization failure.</returns>
    private static bool IsSerializationFailure(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: "40001"
        };
}
