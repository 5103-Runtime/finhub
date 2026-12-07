using FinHub.Api.Data;
using FinHub.Api.DTOs.Transaction;
using FinHub.Api.Models;
using FinHub.Api.Services.Reports;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FinHub.Api.Tests.Services.Reports;

[TestClass]
public sealed class ReportServiceTests(TestContext testContext)
{
    private static readonly Guid UserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid OtherUserId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid ChequingId = Guid.NewGuid();
    private static readonly Guid SavingsId = Guid.NewGuid();
    private static readonly Guid UsAccountId = Guid.NewGuid();
    private static readonly Guid OtherUsersAccountId = Guid.NewGuid();
    private static readonly Guid FoodCategoryId = Guid.NewGuid();
    private static readonly Guid GiftsCategoryId = Guid.NewGuid();
    private static readonly Guid TransferId = Guid.NewGuid();
    private static readonly Guid TransferOutId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid TransferInId = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid CashId = Guid.Parse("00000000-0000-0000-0000-000000000003");
    private static readonly Guid CoffeeId = Guid.Parse("00000000-0000-0000-0000-000000000004");
    private static readonly Guid TeaId = Guid.Parse("00000000-0000-0000-0000-000000000005");
    private static readonly DateOnly TransferDate = new(2026, 11, 12);
    private static readonly DateTime Created = new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);

    private static IEnumerable<object[]> FilterCases =>
    [
        [TransactionFilters.None],
        [TransactionFilters.None with { AccountIds = [ChequingId, UsAccountId, OtherUsersAccountId] }],
        [TransactionFilters.None with { CategoryIds = [FoodCategoryId] }],
        [TransactionFilters.None with { CategoryIds = [GiftsCategoryId], Uncategorized = true }],
        [TransactionFilters.None with { Uncategorized = true }],
        [TransactionFilters.None with { FromDate = new DateOnly(2026, 1, 1), ToDate = new DateOnly(2026, 11, 10) }],
        [TransactionFilters.None with { FromDate = TransferDate, ToDate = TransferDate }],
        [TransactionFilters.None with { MinAmount = -20m, MaxAmount = 0m }],
        [TransactionFilters.None with { MinAmount = 0.01m }]
    ];

    [TestMethod]
    public void Services_ResolveTheReportService()
    {
        using WebApplicationFactory<Program> factory = new();
        using IServiceScope scope = factory.Services.CreateScope();

        IReportService service = scope.ServiceProvider.GetRequiredService<IReportService>();

        Assert.IsInstanceOfType<ReportService>(service);
    }

    [TestMethod]
    public async Task GetReportAsync_ListsTheUsersTransactionsInReportOrder()
    {
        using FinHubDbContext dbContext = await CreateSeededDbContextAsync();
        ReportService service = new(dbContext);

        Report report = await service.GetReportAsync(
            UserId,
            TransactionFilters.None,
            includeLines: true,
            testContext.CancellationToken);

        CollectionAssert.AreEqual(
            new[]
            {
                "Old bill",
                "Card fee",
                "Pay",
                "Coffee",
                "Tea",
                "Cash",
                "Deposit",
                "Snack",
                "Groceries",
                "Free sample",
                "Move to savings",
                "Move to savings",
                "Interest"
            },
            report.Lines!.Select(line => line.Description).ToArray());
        Assert.AreEqual(TransferOutId, report.Lines![10].TransactionId);
        Assert.AreEqual(TransferInId, report.Lines[11].TransactionId);
    }

    [TestMethod]
    public async Task GetReportAsync_NamesTheAccountCurrencyAndCategoryOfEachLine()
    {
        using FinHubDbContext dbContext = await CreateSeededDbContextAsync();
        ReportService service = new(dbContext);

        Report report = await service.GetReportAsync(
            UserId,
            TransactionFilters.None,
            includeLines: true,
            testContext.CancellationToken);

        ReportLine groceries = report.Lines!.Single(line => line.Description == "Groceries");
        ReportLine snack = report.Lines!.Single(line => line.Description == "Snack");
        ReportLine freeSample = report.Lines!.Single(line => line.Description == "Free sample");
        ReportLine pay = report.Lines!.Single(line => line.Description == "Pay");
        Assert.AreEqual(ChequingId, groceries.AccountId);
        Assert.AreEqual("Chequing", groceries.AccountName);
        Assert.AreEqual("CAD", groceries.Currency);
        Assert.AreEqual(FoodCategoryId, groceries.CategoryId);
        Assert.AreEqual("Food", groceries.CategoryName);
        Assert.AreEqual(new DateOnly(2026, 11, 10), groceries.TransactionDate);
        Assert.AreEqual(-80m, groceries.Amount);
        Assert.IsNull(groceries.TransferId);
        Assert.AreEqual("US", snack.AccountName);
        Assert.AreEqual("USD", snack.Currency);
        Assert.AreEqual(GiftsCategoryId, freeSample.CategoryId);
        Assert.AreEqual("Gifts", freeSample.CategoryName);
        Assert.IsNull(pay.CategoryId);
        Assert.IsNull(pay.CategoryName);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task GetReportAsync_AddsUpTheTotalsByCurrencyCategoryAndMonth(bool includeLines)
    {
        using FinHubDbContext dbContext = await CreateSeededDbContextAsync();
        ReportService service = new(dbContext);

        Report report = await service.GetReportAsync(
            UserId,
            TransactionFilters.None,
            includeLines,
            testContext.CancellationToken);

        CollectionAssert.AreEqual(
            new[]
            {
                new ReportTotal("CAD", 1052m, 138m, 914m),
                new ReportTotal("USD", 0m, 5m, -5m)
            },
            report.Totals.ToArray());
        CollectionAssert.AreEqual(
            new[]
            {
                new ReportCategoryTotal(FoodCategoryId, "Food", "CAD", 0m, 80m, -80m),
                new ReportCategoryTotal(FoodCategoryId, "Food", "USD", 0m, 5m, -5m),
                new ReportCategoryTotal(GiftsCategoryId, "Gifts", "CAD", 0m, 0m, 0m),
                new ReportCategoryTotal(null, null, "CAD", 1052m, 58m, 994m)
            },
            report.Categories.ToArray());
        CollectionAssert.AreEqual(
            new[]
            {
                new ReportMonthTotal(new DateOnly(2025, 12, 1), "CAD", 0m, 30m, -30m),
                new ReportMonthTotal(new DateOnly(2026, 11, 1), "CAD", 1052m, 108m, 944m),
                new ReportMonthTotal(new DateOnly(2026, 11, 1), "USD", 0m, 5m, -5m)
            },
            report.Months.ToArray());
    }

    [TestMethod]
    [DynamicData(nameof(FilterCases))]
    public async Task GetReportAsync_AddsUpTheSameTotalsWithAndWithoutLines(TransactionFilters filters)
    {
        using FinHubDbContext dbContext = await CreateSeededDbContextAsync();
        ReportService service = new(dbContext);

        Report detailed = await service.GetReportAsync(
            UserId,
            filters,
            includeLines: true,
            testContext.CancellationToken);
        Report summary = await service.GetReportAsync(
            UserId,
            filters,
            includeLines: false,
            testContext.CancellationToken);

        Assert.IsNotNull(detailed.Lines);
        Assert.IsNull(summary.Lines);
        CollectionAssert.AreEqual(detailed.Totals.ToArray(), summary.Totals.ToArray());
        CollectionAssert.AreEqual(detailed.Categories.ToArray(), summary.Categories.ToArray());
        CollectionAssert.AreEqual(detailed.Months.ToArray(), summary.Months.ToArray());
    }

    [TestMethod]
    public async Task GetReportAsync_AppliesTheFilters()
    {
        using FinHubDbContext dbContext = await CreateSeededDbContextAsync();
        ReportService service = new(dbContext);
        TransactionFilters filters = TransactionFilters.None with { AccountIds = [SavingsId, OtherUsersAccountId] };

        Report report = await service.GetReportAsync(
            UserId,
            filters,
            includeLines: true,
            testContext.CancellationToken);

        CollectionAssert.AreEqual(
            new[] { "Deposit", "Move to savings", "Interest" },
            report.Lines!.Select(line => line.Description).ToArray());
        Assert.AreEqual(1, report.Totals.Count);
        Assert.AreEqual(new ReportTotal("CAD", 52m, 0m, 52m), report.Totals[0]);
    }

    [TestMethod]
    public async Task GetReportAsync_ListsTransferLegsButLeavesThemOutOfTheTotals()
    {
        using FinHubDbContext dbContext = await CreateSeededDbContextAsync();
        ReportService service = new(dbContext);
        TransactionFilters filters = TransactionFilters.None with { FromDate = TransferDate, ToDate = TransferDate };

        Report report = await service.GetReportAsync(
            UserId,
            filters,
            includeLines: true,
            testContext.CancellationToken);

        Assert.AreEqual(2, report.Lines!.Count);
        Assert.IsTrue(report.Lines.All(line => line.TransferId == TransferId));
        Assert.AreEqual(0, report.Totals.Count);
        Assert.AreEqual(0, report.Categories.Count);
        Assert.AreEqual(0, report.Months.Count);
    }

    [TestMethod]
    public async Task GetAccountSummariesAsync_SumsAllRecordedTransactionAmounts()
    {
        using FinHubDbContext dbContext = await CreateSeededDbContextAsync();
        dbContext.Transactions.Add(
            Line(SavingsId, null, new DateOnly(2025, 12, 31), "Earlier transaction", -15m));
        await dbContext.SaveChangesAsync(testContext.CancellationToken);
        ReportService service = new(dbContext);
        TransactionFilters filters = TransactionFilters.None with
        {
            AccountIds = [SavingsId],
            CategoryIds = [FoodCategoryId],
            FromDate = new DateOnly(2026, 11, 1),
            ToDate = new DateOnly(2026, 11, 30),
            MinAmount = 100m,
            Search = "not in seeded data"
        };

        IReadOnlyList<ReportAccountSummary> summaries = await service.GetAccountSummariesAsync(
            UserId,
            filters,
            testContext.CancellationToken);

        ReportAccountSummary summary = summaries.Single();
        Assert.AreEqual(SavingsId, summary.AccountId);
        Assert.AreEqual(337m, summary.CalculatedBalance);
    }

    [TestMethod]
    public async Task GetReportAsync_RejectsFiltersThatFailValidation()
    {
        using FinHubDbContext dbContext = await CreateSeededDbContextAsync();
        ReportService service = new(dbContext);
        TransactionFilters filters = TransactionFilters.None with
        {
            FromDate = new DateOnly(2026, 11, 2),
            ToDate = new DateOnly(2026, 11, 1)
        };

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => service.GetReportAsync(UserId, filters, includeLines: false, testContext.CancellationToken));
    }

    [TestMethod]
    public async Task GetReportAsync_RejectsMissingFilters()
    {
        using FinHubDbContext dbContext = await CreateSeededDbContextAsync();
        ReportService service = new(dbContext);

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(
            () => service.GetReportAsync(UserId, null!, includeLines: false, testContext.CancellationToken));
    }

    [TestMethod]
    public void ReportQueries_TranslateToPostgreSql()
    {
        DbContextOptions<FinHubDbContext> options =
            new DbContextOptionsBuilder<FinHubDbContext>()
                .UseNpgsql("Host=unused")
                .Options;
        using FinHubDbContext dbContext = new(options);
        ReportService service = new(dbContext);
        TransactionFilters filters = TransactionFilters.None with
        {
            AccountIds = [ChequingId, SavingsId],
            CategoryIds = [FoodCategoryId],
            Uncategorized = true,
            FromDate = new DateOnly(2026, 1, 1),
            ToDate = new DateOnly(2026, 12, 31),
            MinAmount = -500m,
            MaxAmount = 500m,
            Search = "coffee"
        };

        string rows = service.ReportRows(UserId, filters).ToQueryString();
        string buckets = service.ReportBuckets(UserId, filters).ToQueryString();

        StringAssert.Contains(rows, "ILIKE");
        StringAssert.Contains(buckets, "GROUP BY");
    }

    private async Task<FinHubDbContext> CreateSeededDbContextAsync()
    {
        DbContextOptions<FinHubDbContext> options =
            new DbContextOptionsBuilder<FinHubDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;
        FinHubDbContext dbContext = new(options);
        dbContext.FinancialAccounts.AddRange(
            Account(ChequingId, UserId, "Chequing", "CAD"),
            Account(SavingsId, UserId, "Savings", "CAD"),
            Account(UsAccountId, UserId, "US", "USD"),
            Account(OtherUsersAccountId, OtherUserId, "Not mine", "CAD"));
        dbContext.Categories.AddRange(
            new Category
            {
                Id = FoodCategoryId,
                UserId = UserId,
                Name = "Food",
                IsSystem = false
            },
            new Category
            {
                Id = GiftsCategoryId,
                UserId = null,
                Name = "Gifts",
                IsSystem = true
            });
        dbContext.Transfers.Add(new Transfer
        {
            Id = TransferId,
            UserId = UserId,
            FromAccountId = ChequingId,
            ToAccountId = SavingsId,
            Amount = 300m,
            TransferDate = TransferDate,
            Description = "Move to savings"
        });

        // Added out of report order on purpose.
        dbContext.Transactions.AddRange(
            Line(SavingsId, null, new DateOnly(2026, 11, 20), "Interest", 2m, balanceAfter: 552m),
            Line(SavingsId, null, TransferDate, "Move to savings", 300m, id: TransferInId, transferId: TransferId, balanceAfter: 550m),
            Line(ChequingId, null, TransferDate, "Move to savings", -300m, id: TransferOutId, transferId: TransferId),
            Line(ChequingId, GiftsCategoryId, new DateOnly(2026, 11, 11), "Free sample", 0m),
            Line(ChequingId, FoodCategoryId, new DateOnly(2026, 11, 10), "Groceries", -80m),
            Line(UsAccountId, FoodCategoryId, new DateOnly(2026, 11, 5), "Snack", -5m),
            Line(SavingsId, null, new DateOnly(2026, 11, 2), "Deposit", 50m, statementLine: 1, balanceAfter: 250m),
            Line(ChequingId, null, new DateOnly(2026, 11, 2), "Cash", -20m, createdAt: Created.AddMinutes(1), id: CashId),
            Line(ChequingId, null, new DateOnly(2026, 11, 2), "Tea", -3m, id: TeaId),
            Line(ChequingId, null, new DateOnly(2026, 11, 2), "Coffee", -4m, id: CoffeeId),
            Line(ChequingId, null, new DateOnly(2026, 11, 2), "Pay", 1000m, statementLine: 2),
            Line(ChequingId, null, new DateOnly(2026, 11, 2), "Card fee", -1m, statementLine: 1),
            Line(ChequingId, null, new DateOnly(2025, 12, 31), "Old bill", -30m),
            Line(OtherUsersAccountId, GiftsCategoryId, new DateOnly(2026, 11, 5), "Someone else's", -5m));
        await dbContext.SaveChangesAsync(testContext.CancellationToken);

        return dbContext;
    }

    private static FinancialAccount Account(Guid id, Guid userId, string name, string currency) => new()
    {
        Id = id,
        UserId = userId,
        Name = name,
        AccountType = "chequing",
        Currency = currency
    };

    private static Transaction Line(
        Guid accountId,
        Guid? categoryId,
        DateOnly date,
        string description,
        decimal amount,
        int? statementLine = null,
        DateTime? createdAt = null,
        Guid? id = null,
        Guid? transferId = null,
        decimal? balanceAfter = null) => new()
        {
            Id = id ?? Guid.NewGuid(),
            AccountId = accountId,
            CategoryId = categoryId,
            TransferId = transferId,
            TransactionDate = date,
            Description = description,
            Amount = amount,
            StatementLine = statementLine,
            BalanceAfter = balanceAfter,
            CreatedAt = createdAt ?? Created
        };
}
