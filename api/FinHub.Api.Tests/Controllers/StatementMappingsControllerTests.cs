using System.Net;
using System.Text;
using System.Text.Json;
using FinHub.Api.Constants;
using FinHub.Api.Controllers;
using FinHub.Api.Data;
using FinHub.Api.DTOs.Admin;
using FinHub.Api.Models;
using FinHub.Api.Services;
using FinHub.Api.Tests.Statements.Csv;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinHub.Api.Tests.Controllers;

[TestClass]
public sealed class StatementMappingsControllerTests
{
    private static readonly Guid AdministratorId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid UserId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    [TestMethod]
    public async Task List_ReturnsMappings_ForAdministrator()
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.Add(CreateProfile(AdministratorId, "administrator"));
        dbContext.StatementMappings.AddRange(SeededMappings.All);
        await dbContext.SaveChangesAsync();

        StatementMappingsController controller = CreateController(dbContext, AdministratorId);

        ActionResult<IReadOnlyList<StatementMappingResponse>> result =
            await controller.List(CancellationToken.None);

        Assert.IsInstanceOfType<OkObjectResult>(result.Result);
        IReadOnlyList<StatementMappingResponse>? mappings =
            ((OkObjectResult)result.Result!).Value as IReadOnlyList<StatementMappingResponse>;
        Assert.IsNotNull(mappings);
        Assert.AreEqual(5, mappings.Count);
    }

    [TestMethod]
    public async Task List_ReturnsForbidden_ForNormalUser()
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.Add(CreateProfile(UserId, "user"));
        await dbContext.SaveChangesAsync();

        StatementMappingsController controller = CreateController(dbContext, UserId);

        ActionResult<IReadOnlyList<StatementMappingResponse>> result =
            await controller.List(CancellationToken.None);

        ObjectResult? response = result.Result as ObjectResult;
        Assert.IsNotNull(response);
        Assert.AreEqual(StatusCodes.Status403Forbidden, response.StatusCode);
        StringAssert.Contains(response.Value?.ToString(), "administrator_required");
    }

    [TestMethod]
    public async Task Create_RejectsCatalogValidationFailure()
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.Add(CreateProfile(AdministratorId, "administrator"));
        await dbContext.SaveChangesAsync();

        StatementMappingsController controller = CreateController(dbContext, AdministratorId);
        StatementMappingRequest request = ToRequest(SeededMappings.All[0] with
        {
            DateFormat = "M/d",
        });

        ActionResult<StatementMappingResponse> result =
            await controller.Create(request, CancellationToken.None);

        Assert.IsInstanceOfType<BadRequestObjectResult>(result.Result);
        string body = JsonSerializer.Serialize(((BadRequestObjectResult)result.Result!).Value);
        StringAssert.Contains(body, "invalid_mapping");
    }

    [TestMethod]
    public async Task Create_StoresValidMapping()
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.Add(CreateProfile(AdministratorId, "administrator"));
        await dbContext.SaveChangesAsync();

        StatementMappingsController controller = CreateController(dbContext, AdministratorId);
        StatementMappingRequest request = ToRequest(SeededMappings.All[0] with
        {
            Bank = "td",
            AccountType = "chequing",
        });

        ActionResult<StatementMappingResponse> result =
            await controller.Create(request, CancellationToken.None);

        Assert.IsInstanceOfType<ObjectResult>(result.Result);
        Assert.AreEqual(StatusCodes.Status201Created, ((ObjectResult)result.Result!).StatusCode);
        Assert.AreEqual(1, await dbContext.StatementMappings.CountAsync());
    }

    [TestMethod]
    public async Task Create_ReturnsConflict_WhenKeyAlreadyExists()
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.Add(CreateProfile(AdministratorId, "administrator"));
        dbContext.StatementMappings.Add(SeededMappings.All[0]);
        await dbContext.SaveChangesAsync();

        StatementMappingsController controller = CreateController(dbContext, AdministratorId);

        ActionResult<StatementMappingResponse> result =
            await controller.Create(ToRequest(SeededMappings.All[0]), CancellationToken.None);

        Assert.IsInstanceOfType<ConflictObjectResult>(result.Result);
        string body = JsonSerializer.Serialize(((ConflictObjectResult)result.Result!).Value);
        StringAssert.Contains(body, "mapping_conflict");
    }

    [TestMethod]
    public async Task Update_RejectsMissingMapping()
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.Add(CreateProfile(AdministratorId, "administrator"));
        await dbContext.SaveChangesAsync();

        StatementMappingsController controller = CreateController(dbContext, AdministratorId);

        ActionResult<StatementMappingResponse> result =
            await controller.Update("rbc", "chequing", ToRequest(SeededMappings.All[0]), CancellationToken.None);

        Assert.IsInstanceOfType<NotFoundObjectResult>(result.Result);
    }

    [TestMethod]
    public async Task Update_ChangesExistingMapping()
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.Add(CreateProfile(AdministratorId, "administrator"));
        dbContext.StatementMappings.Add(SeededMappings.All[0]);
        await dbContext.SaveChangesAsync();

        StatementMappingsController controller = CreateController(dbContext, AdministratorId);
        StatementMappingRequest request = ToRequest(SeededMappings.All[0] with
        {
            DateFormat = "MM/d/yyyy",
        });

        ActionResult<StatementMappingResponse> result =
            await controller.Update("rbc", "chequing", request, CancellationToken.None);

        Assert.IsInstanceOfType<OkObjectResult>(result.Result);
        StatementMapping updated = await dbContext.StatementMappings
            .SingleAsync(mapping => mapping.Bank == "rbc" && mapping.AccountType == "chequing");
        Assert.AreEqual("MM/d/yyyy", updated.DateFormat);
    }

    [TestMethod]
    public async Task Delete_RemovesExistingMapping()
    {
        await using FinHubDbContext dbContext = CreateDbContext();
        dbContext.Profiles.Add(CreateProfile(AdministratorId, "administrator"));
        dbContext.StatementMappings.Add(SeededMappings.All[0]);
        await dbContext.SaveChangesAsync();

        StatementMappingsController controller = CreateController(dbContext, AdministratorId);

        IActionResult result =
            await controller.Delete("rbc", "chequing", CancellationToken.None);

        Assert.IsInstanceOfType<NoContentResult>(result);
        Assert.AreEqual(0, await dbContext.StatementMappings.CountAsync());
    }

    private static StatementMappingRequest ToRequest(StatementMapping mapping) => new(
        mapping.Bank,
        mapping.AccountType,
        mapping.Match,
        mapping.AccountTypeColumn,
        mapping.AccountTypeValues,
        mapping.AccountColumn,
        mapping.DateColumn,
        mapping.DateFormat,
        mapping.DescriptionColumns,
        mapping.AmountColumn,
        mapping.Invert,
        mapping.BalanceColumn,
        mapping.StatusColumn,
        mapping.ImportStatuses);

    private static FinHubDbContext CreateDbContext()
    {
        DbContextOptions<FinHubDbContext> options =
            new DbContextOptionsBuilder<FinHubDbContext>()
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

    private static StatementMappingsController CreateController(
        FinHubDbContext dbContext,
        Guid authenticatedUserId)
    {
        AuthHandler handler = new(authenticatedUserId);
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

        return new StatementMappingsController(dbContext, authClient)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
    }

    private sealed class AuthHandler(Guid userId) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            HttpResponseMessage response = new(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    $$"""{"id":"{{userId}}"}""",
                    Encoding.UTF8,
                    "application/json")
            };
            return Task.FromResult(response);
        }
    }
}
