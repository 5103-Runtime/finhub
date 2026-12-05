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

    [TestMethod]
    [DataRow(HttpStatusCode.Forbidden)]
    [DataRow(HttpStatusCode.OK)]
    public async Task GetSession_ReturnsSignedOut_WhenAccountIsDisabled(HttpStatusCode supabaseStatus)
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.Add(new Profile
        {
            Id = UserId,
            FirstName = "Test",
            LastName = "User",
            DateOfBirth = new DateOnly(1990, 1, 1),
            Role = "user"
        });
        await dbContext.SaveChangesAsync();

        AuthController controller = CreateController(dbContext, UserId, supabaseStatus);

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
        Guid? authenticatedUserId,
        HttpStatusCode? disabledStatus = null)
    {
        HttpClient httpClient = new(new AuthHandler(authenticatedUserId, disabledStatus));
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

    private sealed class AuthHandler(Guid? authenticatedUserId, HttpStatusCode? disabledStatus) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (authenticatedUserId is null)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
            }

            // Supabase reports a ban by refusing the token or on the returned user.
            string body = disabledStatus switch
            {
                HttpStatusCode.Forbidden => """{"code":403,"error_code":"user_banned","msg":"User is banned"}""",
                HttpStatusCode.OK => $$"""{"id":"{{authenticatedUserId}}","banned_until":"2126-01-01T00:00:00Z"}""",
                _ => $$"""{"id":"{{authenticatedUserId}}"}"""
            };
            HttpResponseMessage response = new(disabledStatus ?? HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
            return Task.FromResult(response);
        }
    }
}
