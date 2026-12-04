namespace FinHub.Api.Tests.Statements.Csv;

[TestClass]
public sealed class StatementMappingCatalogTests
{
    private static readonly string[] RbcHeader =
        ["Account Type", "Account Number", "Transaction Date", "Cheque Number", "Description 1", "Description 2", "CAD$", "USD$"];

    private static readonly string[] ScotiabankChequingHeader =
        ["Filter", "Date", "Description", "Sub-description", "Type of Transaction", "Amount", "Balance"];

    private static readonly StatementMappingCatalog Catalog = new(SeededMappings.All);

    [TestMethod]
    public void Constructor_KeepsEverySeededMapping()
    {
        Assert.AreEqual(0, Catalog.Problems.Count);
        CollectionAssert.AreEquivalent(
            new[] { "rbc/chequing", "rbc/credit_card", "rbc/savings", "scotiabank/chequing", "scotiabank/credit_card" },
            Catalog.Mappings.Select(mapping => mapping.Name).ToArray());
    }

    [TestMethod]
    public void Constructor_KeepsTheOtherMappings_WhenOneBreaksARule()
    {
        StatementMappingCatalog catalog = new(SeededMappings.All.Select(
            mapping => mapping.Name == "scotiabank/chequing" ? mapping with { DateFormat = "M/d" } : mapping));

        Assert.AreEqual(4, catalog.Mappings.Count);
        Assert.AreEqual(1, catalog.Problems.Count);
        StringAssert.Contains(catalog.Problems[0], "scotiabank/chequing");
        Assert.IsNull(catalog.Find(ScotiabankChequingHeader, null));
        Assert.AreEqual("rbc/chequing", catalog.Find(RbcHeader, ["Chequing", "0", "10/1/2026", "", "X", "", "1", ""])?.Name);
    }

    [TestMethod]
    public void Constructor_RejectsAMappingNamingAColumnOutsideItsMatchList()
    {
        StatementMapping mapping = Catalog.Mappings.Single(candidate => candidate.Name == "scotiabank/chequing");

        AssertLeftOut(mapping with { DateColumn = "Nope" });
    }

    [TestMethod]
    public void Constructor_RejectsAStatusColumnWithoutImportStatuses()
    {
        StatementMapping mapping = Catalog.Mappings.Single(candidate => candidate.Name == "scotiabank/credit_card");

        AssertLeftOut(mapping with { ImportStatuses = null });
    }

    [TestMethod]
    public void Constructor_RejectsAnAccountTypeColumnWithoutValues()
    {
        StatementMapping mapping = Catalog.Mappings.Single(candidate => candidate.Name == "rbc/chequing");

        AssertLeftOut(mapping with { AccountTypeValues = null });
    }

    [TestMethod]
    public void Constructor_RejectsAMappingWithNoDescriptionColumns()
    {
        StatementMapping mapping = Catalog.Mappings.Single(candidate => candidate.Name == "scotiabank/chequing");

        AssertLeftOut(mapping with { DescriptionColumns = [] });
    }

    [TestMethod]
    [DataRow("", DisplayName = "empty")]
    [DataRow("Q", DisplayName = "not a format")]
    [DataRow("M/d", DisplayName = "no year")]
    public void Constructor_RejectsADateFormatThatCannotReadAFullDate(string format)
    {
        StatementMapping mapping = Catalog.Mappings.Single(candidate => candidate.Name == "scotiabank/chequing");

        AssertLeftOut(mapping with { DateFormat = format });
    }

    [TestMethod]
    public void Constructor_RejectsAnInvalidBankOrAccountType()
    {
        StatementMapping mapping = Catalog.Mappings.Single(candidate => candidate.Name == "scotiabank/chequing");

        AssertLeftOut(mapping with { Bank = " " });
        AssertLeftOut(mapping with { Bank = "scotiabank\n" });
        AssertLeftOut(mapping with { AccountType = "" });
    }

    [TestMethod]
    public void Constructor_RejectsABlankOrNullListEntry()
    {
        StatementMapping mapping = Catalog.Mappings.Single(candidate => candidate.Name == "scotiabank/chequing");

        AssertLeftOut(mapping with { DescriptionColumns = [null!] });
        AssertLeftOut(mapping with { Match = [.. mapping.Match, " "] });
    }

    [TestMethod]
    public void Constructor_RejectsRepeatedOrEmptyOptionalLists()
    {
        StatementMapping mapping = Catalog.Mappings.Single(candidate => candidate.Name == "scotiabank/chequing");

        AssertLeftOut(mapping with { Match = [] });
        AssertLeftOut(mapping with { Match = [.. mapping.Match, "Date"] });
        AssertLeftOut(mapping with { AccountTypeColumn = "Date", AccountTypeValues = [] });
        AssertLeftOut(mapping with { StatusColumn = "Status", ImportStatuses = [] });
    }

    [TestMethod]
    [DataRow(" Extra", DisplayName = "leading space")]
    [DataRow("Extra\u00A0", DisplayName = "trailing no-break space")]
    public void Constructor_RejectsWhitespaceAroundAListEntry(string entry)
    {
        StatementMapping mapping = Catalog.Mappings.Single(candidate => candidate.Name == "scotiabank/chequing");

        AssertLeftOut(mapping with { Match = [.. mapping.Match, entry] });
    }

    [TestMethod]
    [DataRow(" M/d/yyyy", DisplayName = "leading space")]
    [DataRow("M/d/yyyy\u00A0", DisplayName = "trailing no-break space")]
    public void Constructor_RejectsWhitespaceAroundTheDateFormat(string format)
    {
        StatementMapping mapping = Catalog.Mappings.Single(candidate => candidate.Name == "scotiabank/chequing");

        AssertLeftOut(mapping with { DateFormat = format });
    }

    [TestMethod]
    [DataRow("Chequing", "rbc/chequing")]
    [DataRow("Savings", "rbc/savings")]
    [DataRow("chequing", "rbc/chequing")]
    [DataRow(" Visa ", "rbc/credit_card")]
    [DataRow("MasterCard", "rbc/credit_card")]
    [DataRow("Loan", null)]
    public void Find_TellsRbcExportsApartByAccountType(string accountType, string? expected)
    {
        string[] firstRow = [accountType, "0", "10/1/2026", "", "X", "", "1", ""];

        Assert.AreEqual(expected, Catalog.Find(RbcHeader, firstRow)?.Name);
    }

    [TestMethod]
    public void Find_NeedsAFirstRow_WhenBanksShareAHeader()
    {
        Assert.IsNull(Catalog.Find(RbcHeader, null));
    }

    [TestMethod]
    public void MatchesHeader_IgnoresTheAccountType_AndNamesItsColumn()
    {
        Assert.IsTrue(Catalog.MatchesHeader(RbcHeader, out string? column));
        Assert.AreEqual("Account Type", column);
        Assert.IsTrue(Catalog.MatchesHeader(ScotiabankChequingHeader, out column));
        Assert.IsNull(column);
        Assert.IsFalse(Catalog.MatchesHeader(["Date", "Amount"], out column));
        Assert.IsNull(column);
    }

    [TestMethod]
    public void MatchesHeader_RejectsAHeaderThatFitsMappingsReadingDifferentColumns()
    {
        Assert.ThrowsExactly<StatementFormatException>(
            () => Catalog.MatchesHeader([.. RbcHeader, .. ScotiabankChequingHeader], out _));
    }

    [TestMethod]
    public void Find_MatchesOnTheHeaderAlone_AndIgnoresExtraColumns()
    {
        Assert.AreEqual("scotiabank/chequing", Catalog.Find([.. ScotiabankChequingHeader, "Extra"], null)?.Name);
    }

    [TestMethod]
    public void Find_ReturnsNull_WhenAHeaderCellIsMissing()
    {
        Assert.IsNull(Catalog.Find(ScotiabankChequingHeader.Where(cell => cell != "Balance").ToList(), null));
    }

    [TestMethod]
    public void Constructor_ReportsTwoMappingsThatCanDescribeOneFile()
    {
        StatementMapping mapping = Catalog.Mappings.Single(candidate => candidate.Name == "scotiabank/chequing");
        StatementMapping generic = mapping with
        {
            Bank = "other",
            Match = ["Date", "Description", "Amount"],
            DescriptionColumns = ["Description"],
            BalanceColumn = null,
        };

        AssertReportedAsAPair(mapping, mapping with { Bank = "other" });
        AssertReportedAsAPair(mapping, generic);
    }

    [TestMethod]
    public void Constructor_ReportsNestedMappings_WhoseAccountTypeColumnsDiffer()
    {
        StatementMapping mapping = Catalog.Mappings.Single(candidate => candidate.Name == "rbc/chequing");
        StatementMapping other = mapping with { Bank = "other", AccountTypeColumn = "Cheque Number", AccountTypeValues = ["x"] };

        AssertReportedAsAPair(mapping, other);
    }

    [TestMethod]
    public void Find_RejectsOnlyTheFileBothMappingsOfAReportedPairDescribe()
    {
        StatementMapping mapping = Catalog.Mappings.Single(candidate => candidate.Name == "scotiabank/chequing");
        StatementMapping generic = mapping with
        {
            Bank = "other",
            Match = ["Date", "Description", "Amount"],
            DescriptionColumns = ["Description"],
            BalanceColumn = null,
        };
        StatementMappingCatalog catalog = new([mapping, generic]);

        Assert.AreEqual("other/chequing", catalog.Find(["Date", "Description", "Amount"], null)?.Name);
        Assert.ThrowsExactly<StatementFormatException>(() => catalog.Find(ScotiabankChequingHeader, null));
    }

    [TestMethod]
    public void Find_RejectsEveryFileOnTheSharedHeader_WhenAReportedPairReadsDifferentColumns()
    {
        StatementMapping chequing = Catalog.Mappings.Single(candidate => candidate.Name == "rbc/chequing");
        StatementMapping generic = chequing with
        {
            Bank = "other",
            Match = ["Transaction Date", "Description 1", "CAD$"],
            AccountTypeColumn = null,
            AccountTypeValues = null,
            AccountColumn = null,
            DescriptionColumns = ["Description 1"],
        };
        StatementMappingCatalog catalog = new([generic, chequing]);

        Assert.AreEqual(1, catalog.Problems.Count);
        Assert.AreEqual("other/chequing", catalog.Find(["Transaction Date", "Description 1", "CAD$"], null)?.Name);
        Assert.ThrowsExactly<StatementFormatException>(
            () => catalog.Find(RbcHeader, ["Loan", "0", "10/1/2026", "", "X", "", "1", ""]));
    }

    [TestMethod]
    public void Find_LetsTheFirstRowDecide_WhenAReportedPairReadsTheSameColumn()
    {
        StatementMapping chequing = Catalog.Mappings.Single(candidate => candidate.Name == "rbc/chequing");
        StatementMapping credit = Catalog.Mappings.Single(candidate => candidate.Name == "rbc/credit_card");
        StatementMapping visa = credit with { Bank = "other", AccountTypeValues = ["Visa"] };
        StatementMappingCatalog catalog = new([chequing, credit, visa]);

        string[] FirstRow(string accountType) => [accountType, "0", "10/1/2026", "", "X", "", "1", ""];

        Assert.AreEqual(1, catalog.Problems.Count);
        Assert.AreEqual("rbc/chequing", catalog.Find(RbcHeader, FirstRow("Chequing"))?.Name);
        Assert.AreEqual("rbc/credit_card", catalog.Find(RbcHeader, FirstRow("MasterCard"))?.Name);
        Assert.ThrowsExactly<StatementFormatException>(() => catalog.Find(RbcHeader, FirstRow("Visa")));
    }

    [TestMethod]
    public void Find_RejectsAHeaderThatFitsMappingsReadingDifferentColumns()
    {
        string[] header = [.. RbcHeader, .. ScotiabankChequingHeader];

        Assert.AreEqual(0, Catalog.Problems.Count);
        Assert.ThrowsExactly<StatementFormatException>(() => Catalog.Find(header, ["Loan", "0", "10/1/2026", "", "X", "", "1", ""]));
    }

    [TestMethod]
    public void Find_Throws_WhenAFileCarriesTheColumnsOfTwoExports()
    {
        StatementFormatException exception = Assert.ThrowsExactly<StatementFormatException>(
            () => Catalog.Find([.. ScotiabankChequingHeader, "Status", "Associated card number"], null));

        Assert.AreEqual(StatementFormatException.UnknownFormat, exception.ErrorCode);
    }

    private static void AssertLeftOut(StatementMapping mapping)
    {
        StatementMappingCatalog catalog = new([mapping]);

        Assert.AreEqual(0, catalog.Mappings.Count);
        Assert.AreEqual(1, catalog.Problems.Count);
    }

    private static void AssertReportedAsAPair(StatementMapping mapping, StatementMapping other)
    {
        StatementMappingCatalog catalog = new([mapping, other]);

        Assert.AreEqual(2, catalog.Mappings.Count);
        Assert.AreEqual(1, catalog.Problems.Count);
    }
}
