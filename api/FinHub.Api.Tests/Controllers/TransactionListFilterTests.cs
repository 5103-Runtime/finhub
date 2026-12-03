using System.Net;
using System.Text;
using System.Text.Json;
using FinHub.Api.Constants;
using FinHub.Api.Data;
using FinHub.Api.Models;
using FinHub.Api.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace FinHub.Api.Tests.Controllers;

/// <summary>
/// Sends real requests to the transaction list so the filters are bound from the query string.
/// </summary>
[TestClass]
public sealed class TransactionListFilterTests(TestContext testContext)
{
    private const string AccountA = "00000000-0000-0000-0000-00000000000a";
    private const string AccountB = "00000000-0000-0000-0000-00000000000b";
    private const string AccountC = "00000000-0000-0000-0000-00000000000c";
    private const string OtherUsersAccount = "00000000-0000-0000-0000-00000000000d";
    private const string CategoryX = "00000000-0000-0000-0000-0000000000c1";
    private const string CategoryY = "00000000-0000-0000-0000-0000000000c2";

    private static readonly Guid UserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid OtherUserId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    /// <summary>
    /// Verifies each filter against five of the user's transactions, dated November 1 to 5
    /// with amounts -10, -20, -30, 40 and -50, and one transaction of another user.
    /// </summary>
    [TestMethod]
    [DataRow("", "A-X,A-none,B-Y,C-X,C-none")]
    [DataRow("?accountId=" + AccountA, "A-X,A-none")]
    [DataRow("?accountId=" + AccountA + "&accountId=" + AccountB, "A-X,A-none,B-Y")]
    [DataRow("?categoryId=" + CategoryX, "A-X,C-X")]
    [DataRow("?categoryId=" + CategoryX + "&categoryId=" + CategoryY, "A-X,B-Y,C-X")]
    [DataRow("?categoryId=" + CategoryX + "&uncategorized=true", "A-X,A-none,C-X,C-none")]
    [DataRow("?uncategorized=true", "A-none,C-none")]
    [DataRow("?accountId=" + AccountA + "&accountId=" + AccountC + "&categoryId=" + CategoryX, "A-X,C-X")]
    [DataRow("?accountId=" + AccountA + "&accountId=" + OtherUsersAccount, "A-X,A-none")]
    [DataRow("?accountId=&categoryId=", "A-X,A-none,B-Y,C-X,C-none")]
    [DataRow("?accountId=" + AccountA + "&accountId=", "A-X,A-none")]
    [DataRow("?categoryId=&uncategorized=true", "A-none,C-none")]
    [DataRow("?fromDate=2026-11-02&toDate=2026-11-04", "A-none,B-Y,C-X")]
    [DataRow("?fromDate=2026-11-05", "C-none")]
    [DataRow("?toDate=2026-11-01", "A-X")]
    [DataRow("?minAmount=-30&maxAmount=-10", "A-X,A-none,B-Y")]
    [DataRow("?minAmount=0", "C-X")]
    [DataRow("?maxAmount=-50", "C-none")]
    public async Task List_AppliesTheFilters(string query, string expectedDescriptions)
    {
        using TransactionApiFactory factory = new();
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            FinHubDbContext dbContext = scope.ServiceProvider.GetRequiredService<FinHubDbContext>();
            dbContext.FinancialAccounts.AddRange(
                Account(AccountA, UserId),
                Account(AccountB, UserId),
                Account(AccountC, UserId),
                Account(OtherUsersAccount, OtherUserId));
            dbContext.Transactions.AddRange(
                Line("A-X", AccountA, CategoryX, 1, -10m),
                Line("A-none", AccountA, null, 2, -20m),
                Line("B-Y", AccountB, CategoryY, 3, -30m),
                Line("C-X", AccountC, CategoryX, 4, 40m),
                Line("C-none", AccountC, null, 5, -50m),
                Line("D-none", OtherUsersAccount, null, 3, -5m));
            await dbContext.SaveChangesAsync(testContext.CancellationToken);
        }

        using HttpResponseMessage response = await GetAsync(factory, query);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument body = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        string descriptions = string.Join(
            ",",
            body.RootElement.EnumerateArray()
                .Select(transaction => transaction.GetProperty("description").GetString())
                .Order(StringComparer.Ordinal));
        Assert.AreEqual(expectedDescriptions, descriptions);
    }

    /// <summary>
    /// Verifies that an ID that is not a GUID is rejected, alone or among valid ones.
    /// </summary>
    [TestMethod]
    [DataRow("?accountId=not-a-guid")]
    [DataRow("?accountId=" + AccountA + "&accountId=not-a-guid")]
    [DataRow("?categoryId=not-a-guid")]
    public async Task List_RejectsAnIdThatIsNotAGuid(string query)
    {
        using TransactionApiFactory factory = new();

        using HttpResponseMessage response = await GetAsync(factory, query);

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>
    /// Verifies that a filter may list fifty IDs.
    /// </summary>
    [TestMethod]
    [DataRow("accountId")]
    [DataRow("categoryId")]
    public async Task List_AcceptsFiftyIdsInAFilter(string key)
    {
        using TransactionApiFactory factory = new();

        using HttpResponseMessage response = await GetAsync(factory, DistinctIds(key, 50));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>
    /// Verifies that a blank value and a repeated ID do not count toward the limit of fifty IDs.
    /// </summary>
    [TestMethod]
    [DataRow("accountId")]
    [DataRow("categoryId")]
    public async Task List_DoesNotCountBlankOrRepeatedIdsTowardTheLimit(string key)
    {
        using TransactionApiFactory factory = new();
        string query = DistinctIds(key, 50) + $"&{key}=&{key}={NumberedId(1)}";

        using HttpResponseMessage response = await GetAsync(factory, query);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>
    /// Verifies that a filter listing more than fifty IDs is rejected.
    /// </summary>
    [TestMethod]
    [DataRow("accountId")]
    [DataRow("categoryId")]
    public async Task List_RejectsMoreThanFiftyIdsInAFilter(string key)
    {
        using TransactionApiFactory factory = new();

        using HttpResponseMessage response = await GetAsync(factory, DistinctIds(key, 51));

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        using JsonDocument body = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        Assert.AreEqual("too_many_filter_ids", body.RootElement.GetProperty("errorCode").GetString());
    }

    /// <summary>
    /// Sends an authenticated request for the transaction list.
    /// </summary>
    private async Task<HttpResponseMessage> GetAsync(TransactionApiFactory factory, string query)
    {
        HttpClient client = factory.CreateClient();
        using HttpRequestMessage request = new(HttpMethod.Get, "/api/transactions" + query);
        request.Headers.Add("Cookie", $"{AuthCookies.AccessToken}=test-access-token");

        return await client.SendAsync(request, testContext.CancellationToken);
    }

    /// <summary>
    /// Builds a query string that lists the given number of different IDs under one key.
    /// </summary>
    private static string DistinctIds(string key, int count) =>
        "?" + string.Join("&", Enumerable.Range(1, count).Select(number => $"{key}={NumberedId(number)}"));

    /// <summary>
    /// Creates an ID from a number, so each number gives a different ID.
    /// </summary>
    private static Guid NumberedId(int number) => new(number, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    /// <summary>
    /// Creates an account owned by the given user.
    /// </summary>
    private static FinancialAccount Account(string id, Guid userId) => new()
    {
        Id = Guid.Parse(id),
        UserId = userId,
        Name = id,
        AccountType = "chequing",
        Currency = "CAD"
    };

    /// <summary>
    /// Creates a transaction named after its account and category, on the given day of November 2026.
    /// </summary>
    private static Transaction Line(
        string description,
        string accountId,
        string? categoryId,
        int day,
        decimal amount) => new()
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.Parse(accountId),
            CategoryId = categoryId is null ? null : Guid.Parse(categoryId),
            TransactionDate = new DateOnly(2026, 11, day),
            Description = description,
            Amount = amount
        };

    /// <summary>
    /// Hosts the API with an in-memory database and an authentication client that resolves the test user.
    /// </summary>
    private sealed class TransactionApiFactory : WebApplicationFactory<Program>
    {
        private readonly string databaseName = Guid.NewGuid().ToString();

        /// <inheritdoc />
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Supabase:Url", "https://supabase.test");
            builder.UseSetting("Supabase:PublishableKey", "test-key");
            builder.ConfigureTestServices(services =>
            {
                // Program.cs registered the PostgreSQL provider; a context cannot have two.
                foreach (ServiceDescriptor descriptor in services
                    .Where(descriptor =>
                        descriptor.ServiceType == typeof(DbContextOptions<FinHubDbContext>)
                        || descriptor.ServiceType == typeof(DbContextOptions)
                        || descriptor.ServiceType == typeof(IDbContextOptionsConfiguration<FinHubDbContext>))
                    .ToList())
                {
                    services.Remove(descriptor);
                }

                services.AddDbContext<FinHubDbContext>(options => options.UseInMemoryDatabase(databaseName));
                services.AddHttpClient<SupabaseAuthClient>()
                    .ConfigurePrimaryHttpMessageHandler(() => new AuthHandler());
            });
        }
    }

    /// <summary>
    /// Supplies a successful Supabase user response for controller authentication.
    /// </summary>
    private sealed class AuthHandler : HttpMessageHandler
    {
        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    $$"""{"id":"{{UserId}}"}""",
                    Encoding.UTF8,
                    "application/json")
            });
    }
}
