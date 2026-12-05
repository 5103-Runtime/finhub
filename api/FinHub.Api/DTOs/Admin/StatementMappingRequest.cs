namespace FinHub.Api.DTOs.Admin;

/// <summary>
/// Represents an administrator's statement mapping create or update request.
/// </summary>
/// <param name="Bank">The bank identifier.</param>
/// <param name="AccountType">The account type.</param>
/// <param name="Match">The header cells required for the mapping.</param>
/// <param name="AccountTypeColumn">The optional account type discriminator column.</param>
/// <param name="AccountTypeValues">The optional values accepted in the account type column.</param>
/// <param name="AccountColumn">The optional account number column.</param>
/// <param name="DateColumn">The transaction date column.</param>
/// <param name="DateFormat">The .NET date format.</param>
/// <param name="DescriptionColumns">The columns joined to form the description.</param>
/// <param name="AmountColumn">The signed amount column.</param>
/// <param name="Invert">Whether every amount sign is flipped.</param>
/// <param name="BalanceColumn">The optional running balance column.</param>
/// <param name="StatusColumn">The optional row status column.</param>
/// <param name="ImportStatuses">The optional status values that are imported.</param>
public sealed record StatementMappingRequest(
    string? Bank,
    string? AccountType,
    IReadOnlyList<string>? Match,
    string? AccountTypeColumn,
    IReadOnlyList<string>? AccountTypeValues,
    string? AccountColumn,
    string? DateColumn,
    string? DateFormat,
    IReadOnlyList<string>? DescriptionColumns,
    string? AmountColumn,
    bool? Invert,
    string? BalanceColumn,
    string? StatusColumn,
    IReadOnlyList<string>? ImportStatuses);
