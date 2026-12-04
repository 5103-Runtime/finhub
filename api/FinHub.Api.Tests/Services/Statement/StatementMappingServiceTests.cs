using FinHub.Api.Data;
using FinHub.Api.Services.Statement;
using FinHub.Api.Tests.Statements.Csv;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinHub.Api.Tests.Services.Statement;

[TestClass]
public sealed class StatementMappingServiceTests(TestContext testContext)
{
    [TestMethod]
    public void Services_ResolveTheStatementParserAndItsMappingService()
    {
        using WebApplicationFactory<Program> factory = new();
        using IServiceScope scope = factory.Services.CreateScope();

        Assert.IsInstanceOfType<StatementMappingService>(scope.ServiceProvider.GetRequiredService<IStatementMappingService>());
        Assert.IsInstanceOfType<CsvStatementParser>(scope.ServiceProvider.GetServices<IStatementParser>().Single());
    }

    [TestMethod]
    public async Task GetCatalogAsync_LoadsTheStoredMappings()
    {
        using FinHubDbContext dbContext = CreateDbContext();
        dbContext.StatementMappings.AddRange(SeededMappings.All.Reverse().Select(mapping => mapping with { }));
        await dbContext.SaveChangesAsync(testContext.CancellationToken);
        StatementMappingService service = new(dbContext, NullLogger<StatementMappingService>.Instance);

        StatementMappingCatalog catalog = await service.GetCatalogAsync(testContext.CancellationToken);

        Assert.AreEqual(0, catalog.Problems.Count);
        CollectionAssert.AreEqual(
            new[] { "rbc/chequing", "rbc/credit_card", "rbc/savings", "scotiabank/chequing", "scotiabank/credit_card" },
            catalog.Mappings.Select(mapping => mapping.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "Visa", "MasterCard" }, catalog.Mappings[1].AccountTypeValues!.ToArray());
        Assert.IsNull(catalog.Mappings[3].AccountTypeValues);
    }

    [TestMethod]
    public async Task GetCatalogAsync_LeavesOutAMappingThatBreaksARule_AndLogsWhy()
    {
        using FinHubDbContext dbContext = CreateDbContext();
        dbContext.StatementMappings.AddRange(SeededMappings.All.Select(
            mapping => mapping with { DateFormat = mapping.Name == "rbc/savings" ? "M/d" : mapping.DateFormat }));
        await dbContext.SaveChangesAsync(testContext.CancellationToken);
        ListLogger logger = new();
        StatementMappingService service = new(dbContext, logger);

        StatementMappingCatalog catalog = await service.GetCatalogAsync(testContext.CancellationToken);

        Assert.AreEqual(4, catalog.Mappings.Count);
        Assert.AreEqual(1, logger.Entries.Count);
        Assert.AreEqual(LogLevel.Warning, logger.Entries[0].Level);
        StringAssert.Contains(logger.Entries[0].Message, "rbc/savings");
    }

    [TestMethod]
    public async Task GetCatalogAsync_KeepsBothMappingsOfAnOverlappingPair_AndLogsIt()
    {
        using FinHubDbContext dbContext = CreateDbContext();
        StatementMapping chequing = SeededMappings.All.Single(mapping => mapping.Name == "scotiabank/chequing");
        dbContext.StatementMappings.AddRange(SeededMappings.All.Select(mapping => mapping with { }));
        dbContext.StatementMappings.Add(chequing with { Bank = "other" });
        await dbContext.SaveChangesAsync(testContext.CancellationToken);
        ListLogger logger = new();
        StatementMappingService service = new(dbContext, logger);

        StatementMappingCatalog catalog = await service.GetCatalogAsync(testContext.CancellationToken);

        Assert.AreEqual(6, catalog.Mappings.Count);
        Assert.AreEqual(1, logger.Entries.Count);
        Assert.AreEqual(LogLevel.Warning, logger.Entries[0].Level);
        StringAssert.Contains(logger.Entries[0].Message, "other/chequing");
        StringAssert.Contains(logger.Entries[0].Message, "scotiabank/chequing");
    }

    [TestMethod]
    public async Task GetCatalogAsync_Throws_WhenNoMappingIsStored()
    {
        using FinHubDbContext dbContext = CreateDbContext();
        StatementMappingService service = new(dbContext, NullLogger<StatementMappingService>.Instance);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => service.GetCatalogAsync(testContext.CancellationToken));
    }

    [TestMethod]
    public async Task GetCatalogAsync_LogsWhy_AndThrows_WhenNoStoredMappingIsUsable()
    {
        using FinHubDbContext dbContext = CreateDbContext();
        dbContext.StatementMappings.Add(SeededMappings.All[0] with { DateFormat = "M/d" });
        await dbContext.SaveChangesAsync(testContext.CancellationToken);
        ListLogger logger = new();
        StatementMappingService service = new(dbContext, logger);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => service.GetCatalogAsync(testContext.CancellationToken));

        Assert.AreEqual(1, logger.Entries.Count);
        StringAssert.Contains(logger.Entries[0].Message, "rbc/chequing");
    }

    [TestMethod]
    public void StatementMappings_MapToThePostgreSqlTable()
    {
        DbContextOptions<FinHubDbContext> options = new DbContextOptionsBuilder<FinHubDbContext>()
            .UseNpgsql("Host=unused")
            .Options;
        using FinHubDbContext dbContext = new(options);

        IEntityType entity = dbContext.Model.FindEntityType(typeof(StatementMapping))!;

        Assert.AreEqual("statement_mappings", entity.GetTableName());
        CollectionAssert.AreEquivalent(
            new[]
            {
                "bank text", "account_type text", "match text[]", "account_type_column text", "account_type_values text[]",
                "account_column text", "date_column text", "date_format text", "description_columns text[]",
                "amount_column text", "invert boolean", "balance_column text", "status_column text", "import_statuses text[]",
            },
            entity.GetProperties().Select(property => $"{property.GetColumnName()} {property.GetColumnType()}").ToArray());
    }

    /// <summary>
    /// Creates an isolated in-memory database context.
    /// </summary>
    /// <returns>The database context.</returns>
    private static FinHubDbContext CreateDbContext()
    {
        DbContextOptions<FinHubDbContext> options =
            new DbContextOptionsBuilder<FinHubDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;
        return new FinHubDbContext(options);
    }

    /// <summary>
    /// Collects the messages the service logs.
    /// </summary>
    private sealed class ListLogger : ILogger<StatementMappingService>
    {
        /// <summary>
        /// Gets the level and formatted message of each entry, in the order they were logged.
        /// </summary>
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }
}
