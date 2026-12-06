using System.Net;
using System.Text;
using System.Text.Json;
using FinHub.Api.Constants;
using FinHub.Api.Controllers;
using FinHub.Api.Data;
using FinHub.Api.DTOs.Admin;
using FinHub.Api.Models;
using FinHub.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinHub.Api.Tests.Controllers;

[TestClass]
public sealed class UserManagementControllerTests
{
    private static readonly Guid AdministratorId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid UserId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    [TestMethod]
    public async Task List_ReturnsAllUsers_ForAdministrator()
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.AddRange(
            CreateProfile(AdministratorId, "administrator"),
            CreateProfile(UserId, "user"));
        dbContext.AuthUsers.AddRange(
            CreateAuthUser(AdministratorId, "admin@example.com"),
            CreateAuthUser(UserId, "user@example.com"));
        await dbContext.SaveChangesAsync();

        UserManagementController controller = CreateController(dbContext, AdministratorId);

        ActionResult<UserManagementPageResponse> result =
            await controller.List(null, null, cancellationToken: CancellationToken.None);

        Assert.IsInstanceOfType<OkObjectResult>(result.Result);
        UserManagementPageResponse response =
            ((OkObjectResult)result.Result!).Value as UserManagementPageResponse
            ?? throw new AssertFailedException("The response did not contain a user page.");
        Assert.AreEqual(2, response.TotalCount);
        Assert.AreEqual(1, response.UserCount);
        Assert.AreEqual(1, response.AdministratorCount);
        Assert.AreEqual(0, response.Page);
        Assert.AreEqual(25, response.PageSize);
        Assert.AreEqual("admin@example.com", response.Items.Single(user => user.Id == AdministratorId).Email);
        Assert.AreEqual("user@example.com", response.Items.Single(user => user.Id == UserId).Email);
    }

    [TestMethod]
    [DataRow("asc", "a-user@example.com")]
    [DataRow("desc", "z-admin@example.com")]
    [DataRow(null, "z-admin@example.com")]
    public async Task List_SortsByEmail(string? sortOrder, string firstEmail)
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        Profile administrator = CreateProfile(AdministratorId, "administrator");
        administrator.CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        Profile user = CreateProfile(UserId, "user");
        user.CreatedAt = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);
        dbContext.Profiles.AddRange(administrator, user);
        dbContext.AuthUsers.AddRange(
            CreateAuthUser(AdministratorId, "z-admin@example.com"),
            CreateAuthUser(UserId, "a-user@example.com"));
        await dbContext.SaveChangesAsync();

        UserManagementController controller = CreateController(dbContext, AdministratorId);

        ActionResult<UserManagementPageResponse> result =
            await controller.List("email", sortOrder, cancellationToken: CancellationToken.None);

        Assert.IsInstanceOfType<OkObjectResult>(result.Result);
        UserManagementPageResponse response =
            ((OkObjectResult)result.Result!).Value as UserManagementPageResponse
            ?? throw new AssertFailedException("The response did not contain a user page.");
        Assert.AreEqual(firstEmail, response.Items[0].Email);
    }

    [TestMethod]
    public async Task List_ReturnsRequestedPageAndTotalCount()
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        Profile firstUser = CreateProfile(AdministratorId, "administrator");
        firstUser.CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        Profile secondUser = CreateProfile(UserId, "user");
        secondUser.CreatedAt = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);
        Guid thirdUserId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        Profile thirdUser = CreateProfile(thirdUserId, "user");
        thirdUser.CreatedAt = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        dbContext.Profiles.AddRange(firstUser, secondUser, thirdUser);
        dbContext.AuthUsers.AddRange(
            CreateAuthUser(AdministratorId, "first@example.com"),
            CreateAuthUser(UserId, "second@example.com"),
            CreateAuthUser(thirdUserId, "third@example.com"));
        await dbContext.SaveChangesAsync();

        UserManagementController controller = CreateController(dbContext, AdministratorId);

        ActionResult<UserManagementPageResponse> result =
            await controller.List(null, null, 1, 2, null, CancellationToken.None);

        Assert.IsInstanceOfType<OkObjectResult>(result.Result);
        UserManagementPageResponse response =
            ((OkObjectResult)result.Result!).Value as UserManagementPageResponse
            ?? throw new AssertFailedException("The response did not contain a user page.");
        Assert.AreEqual(3, response.TotalCount);
        Assert.AreEqual(1, response.Page);
        Assert.AreEqual(2, response.PageSize);
        Assert.AreEqual("third@example.com", response.Items.Single().Email);

        ActionResult<UserManagementPageResponse> outOfRangeResult =
            await controller.List(null, null, 10, 2, null, CancellationToken.None);
        UserManagementPageResponse outOfRangeResponse =
            ((OkObjectResult)outOfRangeResult.Result!).Value as UserManagementPageResponse
            ?? throw new AssertFailedException("The response did not contain a user page.");
        Assert.AreEqual(1, outOfRangeResponse.Page);
        Assert.AreEqual("third@example.com", outOfRangeResponse.Items.Single().Email);
    }

    [TestMethod]
    public async Task List_SearchesAcrossAllUsersCaseInsensitively()
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        Profile administrator = CreateProfile(AdministratorId, "administrator");
        Profile matchingUser = CreateProfile(UserId, "user");
        matchingUser.FirstName = "Mina";
        matchingUser.LastName = "Nguyen";
        Profile otherUser = CreateProfile(
            Guid.Parse("33333333-3333-3333-3333-333333333333"),
            "user");
        dbContext.Profiles.AddRange(administrator, matchingUser, otherUser);
        dbContext.AuthUsers.AddRange(
            CreateAuthUser(AdministratorId, "admin@example.com"),
            CreateAuthUser(UserId, "mina@example.com"),
            CreateAuthUser(otherUser.Id, "other@example.com"));
        await dbContext.SaveChangesAsync();

        UserManagementController controller = CreateController(dbContext, AdministratorId);

        ActionResult<UserManagementPageResponse> result =
            await controller.List(null, null, 0, 1, "MINA NGUYEN", CancellationToken.None);

        Assert.IsInstanceOfType<OkObjectResult>(result.Result);
        UserManagementPageResponse response =
            ((OkObjectResult)result.Result!).Value as UserManagementPageResponse
            ?? throw new AssertFailedException("The response did not contain a user page.");
        Assert.AreEqual(1, response.TotalCount);
        Assert.AreEqual(1, response.UserCount);
        Assert.AreEqual(0, response.AdministratorCount);
        Assert.AreEqual("mina@example.com", response.Items.Single().Email);
    }

    [TestMethod]
    [DataRow(-1, 25, "invalid_page")]
    [DataRow(int.MaxValue, 100, "invalid_page")]
    [DataRow(0, 0, "invalid_page_size")]
    [DataRow(0, 101, "invalid_page_size")]
    public async Task List_RejectsInvalidPaging(
        int page,
        int pageSize,
        string expectedErrorCode)
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.Add(CreateProfile(AdministratorId, "administrator"));
        await dbContext.SaveChangesAsync();
        UserManagementController controller = CreateController(dbContext, AdministratorId);

        ActionResult<UserManagementPageResponse> result =
            await controller.List(null, null, page, pageSize, cancellationToken: CancellationToken.None);

        Assert.IsInstanceOfType<BadRequestObjectResult>(result.Result);
        string body = JsonSerializer.Serialize(((BadRequestObjectResult)result.Result!).Value);
        StringAssert.Contains(body, expectedErrorCode);
    }

    [TestMethod]
    [DataRow(null, "asc", "missing_sort_field")]
    [DataRow("emailAddress", "asc", "invalid_sort_field")]
    [DataRow("email", "sideways", "invalid_sort_order")]
    public async Task List_RejectsInvalidSorting(
        string? sortBy,
        string? sortOrder,
        string expectedErrorCode)
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.Add(CreateProfile(AdministratorId, "administrator"));
        await dbContext.SaveChangesAsync();

        UserManagementController controller = CreateController(dbContext, AdministratorId);

        ActionResult<UserManagementPageResponse> result =
            await controller.List(sortBy, sortOrder, cancellationToken: CancellationToken.None);

        Assert.IsInstanceOfType<BadRequestObjectResult>(result.Result);
        string body = JsonSerializer.Serialize(((BadRequestObjectResult)result.Result!).Value);
        StringAssert.Contains(body, expectedErrorCode);
    }

    [TestMethod]
    public async Task List_ReturnsForbidden_ForNormalUser()
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.Add(CreateProfile(UserId, "user"));
        await dbContext.SaveChangesAsync();

        UserManagementController controller = CreateController(dbContext, UserId);

        ActionResult<UserManagementPageResponse> result =
            await controller.List(null, null, cancellationToken: CancellationToken.None);

        ObjectResult? response = result.Result as ObjectResult;
        Assert.IsNotNull(response);
        Assert.AreEqual(StatusCodes.Status403Forbidden, response.StatusCode);
        StringAssert.Contains(response.Value?.ToString(), "administrator_required");
    }

    [TestMethod]
    public async Task Get_ReturnsOneUser_ForAdministrator()
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.AddRange(
            CreateProfile(AdministratorId, "administrator"),
            CreateProfile(UserId, "user"));
        dbContext.AuthUsers.AddRange(
            CreateAuthUser(AdministratorId, "admin@example.com"),
            CreateAuthUser(UserId, "user@example.com"));
        await dbContext.SaveChangesAsync();

        UserManagementController controller = CreateController(dbContext, AdministratorId);

        ActionResult<UserManagementResponse> result =
            await controller.Get(UserId, CancellationToken.None);

        Assert.IsInstanceOfType<OkObjectResult>(result.Result);
        UserManagementResponse user =
            ((OkObjectResult)result.Result!).Value as UserManagementResponse
            ?? throw new AssertFailedException("The response did not contain a user.");
        Assert.AreEqual(UserId, user.Id);
        Assert.AreEqual("user@example.com", user.Email);
        Assert.AreEqual("user", user.Role);
    }

    [TestMethod]
    public async Task Get_ReturnsNotFound_WhenUserDoesNotExist()
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.Add(CreateProfile(AdministratorId, "administrator"));
        await dbContext.SaveChangesAsync();

        UserManagementController controller = CreateController(dbContext, AdministratorId);

        ActionResult<UserManagementResponse> result =
            await controller.Get(Guid.NewGuid(), CancellationToken.None);

        Assert.IsInstanceOfType<NotFoundObjectResult>(result.Result);
    }
    [TestMethod]
    [DataRow(null, true)]
    [DataRow(-1, true)]
    [DataRow(1, false)]
    public async Task Get_ReportsWhetherTheAccountIsEnabled(int? bannedForDays, bool expected)
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.AddRange(
            CreateProfile(AdministratorId, "administrator"),
            CreateProfile(UserId, "user"));
        AuthUser authUser = CreateAuthUser(UserId, "user@example.com");
        authUser.BannedUntil = bannedForDays is null
            ? null
            : DateTime.UtcNow.AddDays(bannedForDays.Value);
        dbContext.AuthUsers.AddRange(
            CreateAuthUser(AdministratorId, "admin@example.com"),
            authUser);
        await dbContext.SaveChangesAsync();

        UserManagementController controller = CreateController(dbContext, AdministratorId);

        ActionResult<UserManagementResponse> result =
            await controller.Get(UserId, CancellationToken.None);

        UserManagementResponse user =
            ((OkObjectResult)result.Result!).Value as UserManagementResponse
            ?? throw new AssertFailedException("The response did not contain a user.");
        Assert.AreEqual(expected, user.IsEnabled);
    }

    [TestMethod]
    public async Task UpdateStatus_DisablesThenEnablesTheAccount()
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.AddRange(
            CreateProfile(AdministratorId, "administrator"),
            CreateProfile(UserId, "user"));
        dbContext.AuthUsers.AddRange(
            CreateAuthUser(AdministratorId, "admin@example.com"),
            CreateAuthUser(UserId, "user@example.com"));
        await dbContext.SaveChangesAsync();

        UserManagementController controller = CreateController(dbContext, AdministratorId);

        ActionResult<UserManagementResponse> disabled = await controller.UpdateStatus(
            UserId,
            new UpdateUserStatusRequest { IsEnabled = false },
            CancellationToken.None);

        Assert.IsFalse(((UserManagementResponse)((OkObjectResult)disabled.Result!).Value!).IsEnabled);
        AuthUser stored = await dbContext.AuthUsers
            .AsNoTracking()
            .SingleAsync(user => user.Id == UserId);
        Assert.IsTrue(stored.BannedUntil > DateTime.UtcNow);

        ActionResult<UserManagementResponse> enabled = await controller.UpdateStatus(
            UserId,
            new UpdateUserStatusRequest { IsEnabled = true },
            CancellationToken.None);

        Assert.IsTrue(((UserManagementResponse)((OkObjectResult)enabled.Result!).Value!).IsEnabled);
        stored = await dbContext.AuthUsers
            .AsNoTracking()
            .SingleAsync(user => user.Id == UserId);
        Assert.IsNull(stored.BannedUntil);
    }

    [TestMethod]
    public async Task UpdateStatus_RejectsDisablingOwnAccount()
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.Add(CreateProfile(AdministratorId, "administrator"));
        dbContext.AuthUsers.Add(CreateAuthUser(AdministratorId, "admin@example.com"));
        await dbContext.SaveChangesAsync();

        UserManagementController controller = CreateController(dbContext, AdministratorId);

        ActionResult<UserManagementResponse> result = await controller.UpdateStatus(
            AdministratorId,
            new UpdateUserStatusRequest { IsEnabled = false },
            CancellationToken.None);

        Assert.IsInstanceOfType<BadRequestObjectResult>(result.Result);
        string body = JsonSerializer.Serialize(((BadRequestObjectResult)result.Result!).Value);
        StringAssert.Contains(body, "cannot_disable_own_account");
        AuthUser stored = await dbContext.AuthUsers
            .AsNoTracking()
            .SingleAsync(user => user.Id == AdministratorId);
        Assert.IsNull(stored.BannedUntil);
    }

    [TestMethod]
    public async Task UpdateStatus_ReturnsNotFound_WhenUserDoesNotExist()
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.Add(CreateProfile(AdministratorId, "administrator"));
        await dbContext.SaveChangesAsync();

        UserManagementController controller = CreateController(dbContext, AdministratorId);

        ActionResult<UserManagementResponse> result = await controller.UpdateStatus(
            Guid.NewGuid(),
            new UpdateUserStatusRequest { IsEnabled = false },
            CancellationToken.None);

        Assert.IsInstanceOfType<NotFoundObjectResult>(result.Result);
    }

    [TestMethod]
    public async Task UpdateStatus_ReturnsForbidden_ForNormalUser()
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.Add(CreateProfile(UserId, "user"));
        await dbContext.SaveChangesAsync();

        UserManagementController controller = CreateController(dbContext, UserId);

        ActionResult<UserManagementResponse> result = await controller.UpdateStatus(
            AdministratorId,
            new UpdateUserStatusRequest { IsEnabled = false },
            CancellationToken.None);

        ObjectResult? response = result.Result as ObjectResult;
        Assert.IsNotNull(response);
        Assert.AreEqual(StatusCodes.Status403Forbidden, response.StatusCode);
        StringAssert.Contains(response.Value?.ToString(), "administrator_required");
    }

    [TestMethod]
    [DataRow(HttpStatusCode.OK, """{"id":"11111111-1111-1111-1111-111111111111","banned_until":"2999-01-01T00:00:00Z"}""")]
    [DataRow(HttpStatusCode.Forbidden, """{"code":403,"error_code":"user_banned","msg":"User is banned"}""")]
    public async Task List_ReturnsForbidden_WhenTheAccountIsDisabled(
        HttpStatusCode authStatusCode,
        string authResponseBody)
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.Add(CreateProfile(AdministratorId, "administrator"));
        await dbContext.SaveChangesAsync();

        UserManagementController controller = CreateController(
            dbContext,
            AdministratorId,
            authResponseBody,
            authStatusCode);

        ActionResult<UserManagementPageResponse> result =
            await controller.List(null, null, cancellationToken: CancellationToken.None);

        ObjectResult? response = result.Result as ObjectResult;
        Assert.IsNotNull(response);
        Assert.AreEqual(StatusCodes.Status403Forbidden, response.StatusCode);
        StringAssert.Contains(response.Value?.ToString(), "account_disabled");
    }

    [TestMethod]
    public async Task List_ReturnsUnauthorized_WhenSupabaseRefusesTheTokenForAnotherReason()
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.Add(CreateProfile(AdministratorId, "administrator"));
        await dbContext.SaveChangesAsync();

        UserManagementController controller = CreateController(
            dbContext,
            AdministratorId,
            """{"code":403,"error_code":"bad_jwt","msg":"invalid JWT"}""",
            HttpStatusCode.Forbidden);

        ActionResult<UserManagementPageResponse> result =
            await controller.List(null, null, cancellationToken: CancellationToken.None);

        ObjectResult? response = result.Result as ObjectResult;
        Assert.IsNotNull(response);
        Assert.AreEqual(StatusCodes.Status401Unauthorized, response.StatusCode);
        StringAssert.Contains(response.Value?.ToString(), "invalid_token");
    }

    [TestMethod]
    public async Task List_AllowsAnAccountWhoseBanHasExpired()
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.Add(CreateProfile(AdministratorId, "administrator"));
        await dbContext.SaveChangesAsync();

        UserManagementController controller = CreateController(
            dbContext,
            AdministratorId,
            """{"id":"11111111-1111-1111-1111-111111111111","banned_until":"2000-01-01T00:00:00Z"}""");

        ActionResult<UserManagementPageResponse> result =
            await controller.List(null, null, cancellationToken: CancellationToken.None);

        Assert.IsInstanceOfType<OkObjectResult>(result.Result);
    }

    private static FinHubDbContext CreateDbContext()
    {
        DbContextOptions<FinHubDbContext> options = new DbContextOptionsBuilder<FinHubDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new FinHubDbContext(options);
    }

    private static Profile CreateProfile(Guid id, string role) => new()
    {
        Id = id,
        FirstName = "Test",
        LastName = "User",
        PreferredName = null,
        DateOfBirth = new DateOnly(1990, 1, 1),
        Role = role,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    };

    private static AuthUser CreateAuthUser(Guid id, string email) => new()
    {
        Id = id,
        Email = email
    };

    private static UserManagementController CreateController(
        FinHubDbContext dbContext,
        Guid authenticatedUserId,
        string? authResponseBody = null,
        HttpStatusCode authStatusCode = HttpStatusCode.OK)
    {
        AuthHandler handler = new(
            authStatusCode,
            authResponseBody ?? $$"""{"id":"{{authenticatedUserId}}"}""");
        HttpClient httpClient = new(handler);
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
        httpContext.Request.Headers.Cookie =
            $"{AuthCookies.AccessToken}=test-access-token";

        return new UserManagementController(dbContext, authClient)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
    }

    private sealed class AuthHandler(HttpStatusCode statusCode, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            HttpResponseMessage response = new(statusCode)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
            return Task.FromResult(response);
        }
    }
}
