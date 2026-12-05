using System.Globalization;
using System.Text.RegularExpressions;

namespace FinHub.Api.Statements.Csv;

/// <summary>
/// Holds the bank statement mappings and selects the one that describes an uploaded file.
/// </summary>
public sealed class StatementMappingCatalog
{
    /// <summary>
    /// Validates one mapping using the catalog's rules.
    /// </summary>
    /// <param name="mapping">The mapping to validate.</param>
    /// <returns>The first validation problem, or null when the mapping is usable.</returns>
    public static string? ValidateMapping(StatementMapping mapping) => Validate(mapping);

    /// <summary>
    /// Initializes the catalog from the given mappings. A mapping that breaks a rule is left out and named in
    /// <see cref="Problems"/>, so one bad mapping cannot stop the others from parsing.
    /// </summary>
    /// <param name="mappings">The mappings to select from.</param>
    public StatementMappingCatalog(IEnumerable<StatementMapping> mappings)
    {
        List<StatementMapping> usable = [];
        List<string> problems = [];

        foreach (StatementMapping mapping in mappings)
        {
            if (Validate(mapping) is string problem)
            {
                problems.Add(problem);
            }
            else
            {
                usable.Add(mapping);
            }
        }

        for (int first = 0; first < usable.Count; first++)
        {
            for (int second = first + 1; second < usable.Count; second++)
            {
                if (ValidateDistinct(usable[first], usable[second]) is string problem)
                {
                    problems.Add(problem);
                }
            }
        }

        Mappings = usable;
        Problems = problems;
    }

    /// <summary>
    /// Gets every mapping the catalog selects from.
    /// </summary>
    public IReadOnlyList<StatementMapping> Mappings { get; }

    /// <summary>
    /// Gets what is wrong with the mappings the catalog was given: one entry for each mapping left out, and one for
    /// each pair that can both describe one file. Empty when every mapping is usable.
    /// </summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>
    /// Finds the mapping whose header signature and account type describe a file.
    /// </summary>
    /// <param name="header">The file's header cells.</param>
    /// <param name="firstRow">The file's first data row, or null when it has none.</param>
    /// <returns>The matching mapping, or null when no mapping describes the file.</returns>
    /// <exception cref="StatementFormatException">Thrown when more than one mapping matches, which happens when a file carries the columns of two exports at once, or when the header fits mappings that do not all read the same account type column.</exception>
    public StatementMapping? Find(IReadOnlyList<string> header, IReadOnlyList<string>? firstRow)
    {
        List<StatementMapping> matches = Candidates(header)
            .Where(mapping => Matches(mapping, header, firstRow))
            .ToList();

        return matches.Count switch
        {
            0 => null,
            1 => matches[0],
            _ => throw MoreThanOneExport(),
        };
    }

    /// <summary>
    /// Checks whether a header carries any mapping's signature, whatever its account type column says, and names that
    /// column. Lets the parser tell an unknown export from a known one with a blank or unsupported account type.
    /// </summary>
    /// <param name="header">The file's header cells.</param>
    /// <param name="accountTypeColumn">The account type column of the first mapping whose signature is present, or null.</param>
    /// <returns>True when every match cell of at least one mapping is present.</returns>
    /// <exception cref="StatementFormatException">Thrown when the header fits mappings that do not all read the same account type column.</exception>
    public bool MatchesHeader(IReadOnlyList<string> header, out string? accountTypeColumn)
    {
        StatementMapping? match = Candidates(header).FirstOrDefault();
        accountTypeColumn = match?.AccountTypeColumn;
        return match is not null;
    }

    /// <summary>
    /// Lists the mappings whose signature a header carries, and throws when they do not all read the same account
    /// type column.
    /// </summary>
    private List<StatementMapping> Candidates(IReadOnlyList<string> header)
    {
        List<StatementMapping> candidates = Mappings
            .Where(mapping => SignaturePresent(mapping, header))
            .ToList();

        // A first row can only choose between mappings that read the same account type column.
        if (candidates.Select(mapping => mapping.AccountTypeColumn).Distinct(StringComparer.Ordinal).Count() > 1)
        {
            throw MoreThanOneExport();
        }

        return candidates;
    }

    /// <summary>
    /// Names the first rule a mapping breaks, or returns null. A mapping that breaks one could never parse a file correctly.
    /// </summary>
    private static string? Validate(StatementMapping mapping)
    {
        if (string.IsNullOrWhiteSpace(mapping.Bank) || string.IsNullOrWhiteSpace(mapping.AccountType))
        {
            return $"Mapping {mapping.Name} has a blank bank or account type.";
        }

        if (!Regex.IsMatch(mapping.Bank, @"\A[a-z0-9_]+\z", RegexOptions.CultureInvariant))
        {
            return $"Mapping {mapping.Name} has a bank name that is not lowercase letters, digits, or underscores.";
        }

        if (mapping.AccountType is not ("chequing" or "savings" or "credit_card"))
        {
            return $"Mapping {mapping.Name} has an unsupported account type.";
        }

        if (string.IsNullOrWhiteSpace(mapping.DateColumn)
            || string.IsNullOrWhiteSpace(mapping.DateFormat)
            || string.IsNullOrWhiteSpace(mapping.AmountColumn))
        {
            return $"Mapping {mapping.Name} has a missing date, date format, or amount column.";
        }

        if (!RoundTrips(mapping.DateFormat))
        {
            return $"Mapping {mapping.Name} has a date format that cannot read a full date: \"{mapping.DateFormat}\".";
        }

        if (mapping.Match is null || mapping.DescriptionColumns is null)
        {
            return $"Mapping {mapping.Name} has a missing required list.";
        }

        if (mapping.Match.Count == 0)
        {
            return $"Mapping {mapping.Name} has an empty match list.";
        }

        if (mapping.DescriptionColumns.Count == 0)
        {
            return $"Mapping {mapping.Name} lists no description columns.";
        }

        if (mapping.AccountTypeValues is { Count: 0 } || mapping.ImportStatuses is { Count: 0 })
        {
            return $"Mapping {mapping.Name} has an empty optional list.";
        }

        if ((mapping.AccountTypeColumn is not null) != (mapping.AccountTypeValues is { Count: > 0 }))
        {
            return $"Mapping {mapping.Name} must set account_type_column and account_type_values together.";
        }

        if ((mapping.StatusColumn is not null) != (mapping.ImportStatuses is { Count: > 0 }))
        {
            return $"Mapping {mapping.Name} must set status_column and import_statuses together.";
        }

        IEnumerable<string?>[] lists = [mapping.Match, mapping.DescriptionColumns, mapping.AccountTypeValues ?? [], mapping.ImportStatuses ?? []];
        if (lists.Any(list => list.Any(string.IsNullOrWhiteSpace)))
        {
            return $"Mapping {mapping.Name} has a blank or null list entry.";
        }

        if (lists.Any(list => list
            .Where(entry => entry is not null)
            .Select(entry => entry!)
            .Distinct(StringComparer.Ordinal)
            .Count() != list.Count()))
        {
            return $"Mapping {mapping.Name} has a repeated list entry.";
        }

        // The parser trims header cells and values before comparing them, so a padded entry or format never matches.
        if (mapping.DateFormat != mapping.DateFormat.Trim() || lists.Any(list => list.Any(entry => entry != entry!.Trim())))
        {
            return $"Mapping {mapping.Name} has whitespace at either end of a list entry or of its date format.";
        }

        string[] missing = [.. mapping.ReferencedColumns.Except(mapping.Match, StringComparer.Ordinal)];
        if (missing.Length > 0)
        {
            return $"Mapping {mapping.Name} uses {string.Join(", ", missing)}, which its match list lacks.";
        }

        return null;
    }

    /// <summary>
    /// Checks that a date format writes a date and reads it back whole, so a mapping typo is caught when the catalog
    /// is built instead of failing every row, or throwing, on upload.
    /// </summary>
    private static bool RoundTrips(string format)
    {
        DateOnly sample = new(2001, 2, 3);
        try
        {
            return DateOnly.TryParseExact(
                sample.ToString(format, CultureInfo.InvariantCulture), format, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly parsed)
                && parsed == sample;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>
    /// Names two mappings that could both describe one file, or returns null: one match list inside the other, with
    /// no account type values to tell them apart. Both stay in the catalog; a file they both describe is rejected.
    /// </summary>
    private static string? ValidateDistinct(StatementMapping mapping, StatementMapping other)
    {
        bool nested = SignaturePresent(mapping, other.Match) || SignaturePresent(other, mapping.Match);
        bool separable = mapping.AccountTypeColumn is not null
            && string.Equals(mapping.AccountTypeColumn, other.AccountTypeColumn, StringComparison.Ordinal)
                && !mapping.AccountTypeValues!.Intersect(other.AccountTypeValues!, StringComparer.OrdinalIgnoreCase).Any();

        return nested && !separable
            ? $"Mappings {mapping.Name} and {other.Name} can both describe one file."
            : null;
    }

    /// <summary>
    /// Creates the error for a file that more than one mapping could describe.
    /// </summary>
    private static StatementFormatException MoreThanOneExport() =>
        new(StatementFormatException.UnknownFormat, "The file's columns match more than one supported bank export.");

    /// <summary>
    /// Checks whether a mapping's header signature, and account type value when it has one, match a file.
    /// </summary>
    private static bool Matches(
        StatementMapping mapping,
        IReadOnlyList<string> header,
        IReadOnlyList<string>? firstRow)
    {
        if (!SignaturePresent(mapping, header))
        {
            return false;
        }

        if (mapping.AccountTypeColumn is null)
        {
            return true;
        }

        int column = IndexOf(header, mapping.AccountTypeColumn);
        if (firstRow is null || column < 0 || column >= firstRow.Count)
        {
            return false;
        }

        return mapping.AccountTypeValues!.Contains(firstRow[column].Trim(), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Checks whether every cell in a mapping's match list is present in a header.
    /// </summary>
    private static bool SignaturePresent(StatementMapping mapping, IReadOnlyList<string> header) =>
        mapping.Match.All(cell => header.Contains(cell, StringComparer.Ordinal));

    /// <summary>
    /// Returns the position of a header cell, or -1 when it is absent.
    /// </summary>
    private static int IndexOf(IReadOnlyList<string> header, string cell)
    {
        for (int index = 0; index < header.Count; index++)
        {
            if (string.Equals(header[index], cell, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return -1;
    }
}
