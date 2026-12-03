using FinHub.Api.Services.Reports;

namespace FinHub.Api.Tests.Services.Reports;

[TestClass]
public sealed class ReportRulesTests
{
    private static readonly DateOnly November = new(2026, 11, 10);
    private static readonly DateOnly NovemberMonth = new(2026, 11, 1);
    private static readonly DateTime Created = new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid ChequingId = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid SavingsId = Guid.Parse("00000000-0000-0000-0000-00000000000b");
    private static readonly Guid FoodCategoryId = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    private static readonly Guid SalaryCategoryId = Guid.Parse("00000000-0000-0000-0000-0000000000c2");
    private static readonly Guid TransferId = Guid.NewGuid();

    [TestMethod]
    public void SortLines_OrdersByDateThenAccountThenStatementLineThenCreationTimeThenId()
    {
        List<ReportRow> rows =
        [
            Row("7 other account", accountId: SavingsId, accountName: "Savings", statementLine: 1),
            Row("6 created later", createdAt: Created.AddMinutes(1), id: Guid.Parse("00000000-0000-0000-0000-000000000001")),
            Row("5 higher ID", id: Guid.Parse("00000000-0000-0000-0000-000000000003")),
            Row("4 lower ID", id: Guid.Parse("00000000-0000-0000-0000-000000000002")),
            Row("3 second statement line", statementLine: 2, createdAt: Created.AddMinutes(-1)),
            Row("2 first statement line", statementLine: 1),
            Row("1 earlier date", date: November.AddDays(-1), accountId: SavingsId, accountName: "Savings")
        ];

        List<ReportLine> lines = ReportRules.SortLines(rows);

        CollectionAssert.AreEqual(
            new[]
            {
                "1 earlier date",
                "2 first statement line",
                "3 second statement line",
                "4 lower ID",
                "5 higher ID",
                "6 created later",
                "7 other account"
            },
            lines.Select(line => line.Description).ToArray());
    }

    [TestMethod]
    public void SortLines_OrdersAccentedAndLowercaseAccountNamesAlphabetically()
    {
        List<ReportRow> rows =
        [
            Row("fourth", accountId: Guid.NewGuid(), accountName: "savings"),
            Row("third", accountId: Guid.NewGuid(), accountName: "Euros"),
            Row("second", accountId: Guid.NewGuid(), accountName: "Épargne"),
            Row("first", accountId: Guid.NewGuid(), accountName: "Chequing")
        ];

        List<ReportLine> lines = ReportRules.SortLines(rows);

        CollectionAssert.AreEqual(
            new[] { "first", "second", "third", "fourth" },
            lines.Select(line => line.Description).ToArray());
    }

    [TestMethod]
    public void SortLines_KeepsAccountsThatShareANameApart()
    {
        List<ReportRow> rows =
        [
            Row("second account, line 2", accountId: SavingsId, accountName: "Joint", statementLine: 2),
            Row("first account, line 2", accountId: ChequingId, accountName: "Joint", statementLine: 2),
            Row("second account, line 1", accountId: SavingsId, accountName: "Joint", statementLine: 1),
            Row("first account, line 1", accountId: ChequingId, accountName: "Joint", statementLine: 1)
        ];

        List<ReportLine> lines = ReportRules.SortLines(rows);

        CollectionAssert.AreEqual(
            new[]
            {
                "first account, line 1",
                "first account, line 2",
                "second account, line 1",
                "second account, line 2"
            },
            lines.Select(line => line.Description).ToArray());
    }

    [TestMethod]
    public void ToBuckets_AddsUpIncomeAndSpendingByCategoryMonthAndCurrency()
    {
        List<ReportLine> lines =
        [
            Line(-60m, categoryId: FoodCategoryId, categoryName: "Food"),
            Line(-15m, categoryId: FoodCategoryId, categoryName: "Food"),
            Line(10m, categoryId: FoodCategoryId, categoryName: "Food"),
            Line(-5m, currency: "USD", categoryId: FoodCategoryId, categoryName: "Food"),
            Line(-8m, date: new DateOnly(2026, 10, 31), categoryId: FoodCategoryId, categoryName: "Food"),
            Line(-40m)
        ];

        List<ReportBucket> buckets = ReportRules.ToBuckets(lines);

        CollectionAssert.AreEquivalent(
            new[]
            {
                new ReportBucket("CAD", FoodCategoryId, "Food", NovemberMonth, 10m, 75m),
                new ReportBucket("USD", FoodCategoryId, "Food", NovemberMonth, 0m, 5m),
                new ReportBucket("CAD", FoodCategoryId, "Food", new DateOnly(2026, 10, 1), 0m, 8m),
                new ReportBucket("CAD", null, null, NovemberMonth, 0m, 40m)
            },
            buckets);
    }

    [TestMethod]
    public void ToBuckets_LeavesOutTransferLegs()
    {
        List<ReportLine> lines =
        [
            Line(-100m, transferId: TransferId),
            Line(100m, currency: "USD", transferId: TransferId)
        ];

        List<ReportBucket> buckets = ReportRules.ToBuckets(lines);

        Assert.AreEqual(0, buckets.Count);
    }

    [TestMethod]
    public void ToBuckets_CountsAZeroAmount()
    {
        List<ReportBucket> buckets = ReportRules.ToBuckets([Line(0m)]);

        Assert.AreEqual(1, buckets.Count);
        Assert.AreEqual(new ReportBucket("CAD", null, null, NovemberMonth, 0m, 0m), buckets[0]);
    }

    [TestMethod]
    public void BuildTotals_AddsUpEachCurrency()
    {
        List<ReportBucket> buckets =
        [
            Bucket(500m, 0m, currency: "USD"),
            Bucket(1000m, 200m),
            Bucket(0m, 50m, categoryId: FoodCategoryId, categoryName: "Food")
        ];

        List<ReportTotal> totals = ReportRules.BuildTotals(buckets);

        Assert.AreEqual(2, totals.Count);
        Assert.AreEqual(new ReportTotal("CAD", 1000m, 250m, 750m), totals[0]);
        Assert.AreEqual(new ReportTotal("USD", 500m, 0m, 500m), totals[1]);
    }

    [TestMethod]
    public void BuildCategoryTotals_AddsUpEachCategoryAndCurrencyWithUncategorizedLast()
    {
        List<ReportBucket> buckets =
        [
            Bucket(0m, 40m),
            Bucket(2000m, 0m, categoryId: SalaryCategoryId, categoryName: "Salary"),
            Bucket(10m, 75m, categoryId: FoodCategoryId, categoryName: "food"),
            Bucket(0m, 8m, month: new DateOnly(2026, 10, 1), categoryId: FoodCategoryId, categoryName: "food"),
            Bucket(0m, 5m, currency: "USD", categoryId: FoodCategoryId, categoryName: "food")
        ];

        List<ReportCategoryTotal> totals = ReportRules.BuildCategoryTotals(buckets);

        Assert.AreEqual(4, totals.Count);
        Assert.AreEqual(new ReportCategoryTotal(FoodCategoryId, "food", "CAD", 10m, 83m, -73m), totals[0]);
        Assert.AreEqual(new ReportCategoryTotal(FoodCategoryId, "food", "USD", 0m, 5m, -5m), totals[1]);
        Assert.AreEqual(new ReportCategoryTotal(SalaryCategoryId, "Salary", "CAD", 2000m, 0m, 2000m), totals[2]);
        Assert.AreEqual(new ReportCategoryTotal(null, null, "CAD", 0m, 40m, -40m), totals[3]);
    }

    [TestMethod]
    public void BuildMonthTotals_AddsUpEachMonthAndCurrencyOldestFirst()
    {
        List<ReportBucket> buckets =
        [
            Bucket(0m, 7m, currency: "USD"),
            Bucket(100m, 30m),
            Bucket(0m, 20m, categoryId: FoodCategoryId, categoryName: "Food"),
            Bucket(0m, 10m, month: new DateOnly(2026, 1, 1)),
            Bucket(0m, 25m, month: new DateOnly(2025, 12, 1))
        ];

        List<ReportMonthTotal> totals = ReportRules.BuildMonthTotals(buckets);

        Assert.AreEqual(4, totals.Count);
        Assert.AreEqual(new ReportMonthTotal(new DateOnly(2025, 12, 1), "CAD", 0m, 25m, -25m), totals[0]);
        Assert.AreEqual(new ReportMonthTotal(new DateOnly(2026, 1, 1), "CAD", 0m, 10m, -10m), totals[1]);
        Assert.AreEqual(new ReportMonthTotal(NovemberMonth, "CAD", 100m, 50m, 50m), totals[2]);
        Assert.AreEqual(new ReportMonthTotal(NovemberMonth, "USD", 0m, 7m, -7m), totals[3]);
    }

    [TestMethod]
    public void BuildReport_ListsTheLinesInOrderAndAddsUpTheirTotals()
    {
        List<ReportRow> rows =
        [
            Row("second", amount: -100m, statementLine: 2, transferId: TransferId),
            Row("first", amount: 100m, statementLine: 1)
        ];

        Report report = ReportRules.BuildReport(rows);

        CollectionAssert.AreEqual(
            new[] { "first", "second" },
            report.Lines!.Select(line => line.Description).ToArray());
        Assert.AreEqual(1, report.Totals.Count);
        Assert.AreEqual(new ReportTotal("CAD", 100m, 0m, 100m), report.Totals[0]);
        Assert.AreEqual(1, report.Categories.Count);
        Assert.AreEqual(1, report.Months.Count);
    }

    [TestMethod]
    public void BuildReport_OfNoTransactionsHasNoTotals()
    {
        Report report = ReportRules.BuildReport([]);

        Assert.AreEqual(0, report.Totals.Count);
        Assert.AreEqual(0, report.Categories.Count);
        Assert.AreEqual(0, report.Months.Count);
        Assert.AreEqual(0, report.Lines!.Count);
    }

    [TestMethod]
    public void BuildSummary_CarriesTheTotalsWithoutLines()
    {
        Report report = ReportRules.BuildSummary([Bucket(100m, 40m)]);

        Assert.IsNull(report.Lines);
        Assert.AreEqual(new ReportTotal("CAD", 100m, 40m, 60m), report.Totals[0]);
        Assert.AreEqual(new ReportCategoryTotal(null, null, "CAD", 100m, 40m, 60m), report.Categories[0]);
        Assert.AreEqual(new ReportMonthTotal(NovemberMonth, "CAD", 100m, 40m, 60m), report.Months[0]);
    }

    /// <summary>
    /// Creates a report line on the chequing account.
    /// </summary>
    private static ReportLine Line(
        decimal amount,
        DateOnly? date = null,
        string currency = "CAD",
        Guid? categoryId = null,
        string? categoryName = null,
        Guid? transferId = null) => new(
            Guid.NewGuid(),
            date ?? November,
            ChequingId,
            "Chequing",
            currency,
            categoryId,
            categoryName,
            transferId,
            "Test transaction",
            amount);

    /// <summary>
    /// Creates a report line with the fields that decide its position; a manual entry on the
    /// chequing account unless told otherwise.
    /// </summary>
    private static ReportRow Row(
        string description,
        DateOnly? date = null,
        Guid? accountId = null,
        string accountName = "Chequing",
        int? statementLine = null,
        DateTime? createdAt = null,
        Guid? id = null,
        decimal amount = -1m,
        Guid? transferId = null) => new(
            new ReportLine(
                id ?? Guid.Parse("00000000-0000-0000-0000-000000000009"),
                date ?? November,
                accountId ?? ChequingId,
                accountName,
                "CAD",
                null,
                null,
                transferId,
                description,
                amount),
            statementLine,
            createdAt ?? Created);

    /// <summary>
    /// Creates a bucket; uncategorized, in November 2026, and in Canadian dollars unless told otherwise.
    /// </summary>
    private static ReportBucket Bucket(
        decimal income,
        decimal spending,
        DateOnly? month = null,
        string currency = "CAD",
        Guid? categoryId = null,
        string? categoryName = null) => new(
            currency,
            categoryId,
            categoryName,
            month ?? NovemberMonth,
            income,
            spending);
}
