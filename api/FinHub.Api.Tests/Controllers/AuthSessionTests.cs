using System.Net;
using System.Text;
using System.Text.Json;
using FinHub.Api.Constants;
using FinHub.Api.Controllers;
using FinHub.Api.Data;
using FinHub.Api.Models;
using FinHub.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinHub.Api.Tests.Controllers;

[TestClass]
public sealed class AuthSessionTests
{
    private static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [TestMethod]
    [DataRow("user")]
    [DataRow("administrator")]
    public async Task GetSession_ReturnsTheApplicationRole(string role)
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.Add(new Profile
        {
            Id = UserId,
            FirstName = "Test",
            LastName = "User",
            DateOfBirth = new DateOnly(1990, 1, 1),
            Role = role
        });
        await dbContext.SaveChangesAsync();

        AuthController controller = CreateController(dbContext, UserId);

        IActionResult result = await controller.GetSession(CancellationToken.None);

        JsonElement session = GetSessionResponse(result);
        Assert.AreEqual(role, session.GetProperty("role").GetString());
        Assert.IsTrue(session.GetProperty("authenticated").GetBoolean());
    }

    [TestMethod]
    public async Task GetSession_ReturnsNullRole_WhenProfileDoesNotExist()
    {
        await using FinHubDbContext dbContext = CreateDbContext();

        AuthController controller = CreateController(dbContext, UserId);

        IActionResult result = await controller.GetSession(CancellationToken.None);

        JsonElement session = GetSessionResponse(result);
        Assert.IsTrue(session.GetProperty("authenticated").GetBoolean());
        Assert.AreEqual(JsonValueKind.Null, session.GetProperty("role").ValueKind);
        Assert.IsTrue(session.GetProperty("requiresProfileSetup").GetBoolean());
    }

    [TestMethod]
    public async Task GetSession_ReturnsNullRole_WhenUnauthenticated()
    {
        await using FinHubDbContext dbContext = CreateDbContext();

        AuthController controller = CreateController(dbContext, authenticatedUserId: null);

        IActionResult result = await controller.GetSession(CancellationToken.None);

        JsonElement session = GetSessionResponse(result);
        Assert.IsFalse(session.GetProperty("authenticated").GetBoolean());
        Assert.AreEqual(JsonValueKind.Null, session.GetProperty("role").ValueKind);
    }

    private static JsonElement GetSessionResponse(IActionResult result)
    {
        Assert.IsInstanceOfType<OkObjectResult>(result);
        string json = JsonSerializer.Serialize(((OkObjectResult)result).Value);
        using JsonDocument document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static FinHubDbContext CreateDbContext()
    {
        DbContextOptions<FinHubDbContext> options = new DbContextOptionsBuilder<FinHubDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new FinHubDbContext(options);
    }

    private static AuthController CreateController(
        FinHubDbContext dbContext,
        Guid? authenticatedUserId)
    {
        HttpClient httpClient = new(new AuthHandler(authenticatedUserId));
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Supabase:Url"] = "https://supabase.test",
                ["Supabase:PublishableKey"] = "test-key"
            })
            .Build();
        SupabaseAuthClient authClient = new(
            httpClient,
            configuration,
            NullLogger<SupabaseAuthClient>.Instance);

        DefaultHttpContext httpContext = new();
        if (authenticatedUserId is not null)
        {
            httpContext.Request.Headers.Cookie = $"{AuthCookies.AccessToken}=test-access-token";
        }

        return new AuthController(authClient, dbContext, NullLogger<AuthController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
    }

    private sealed class AuthHandler(Guid? authenticatedUserId) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            HttpResponseMessage response = authenticatedUserId is null
                ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                : new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        $$"""{"id":"{{authenticatedUserId}}"}""",
                        Encoding.UTF8,
                        "application/json")
                };
            return Task.FromResult(response);
        }
    }
}
