using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace FinHub.Api.Tests;

[TestClass]
public sealed class ApiCacheControlTests(TestContext testContext)
{
    [TestMethod]
    [DataRow("/api/health", HttpStatusCode.OK)]
    [DataRow("/api/profile", HttpStatusCode.Unauthorized)]
    [DataRow("/api/no-such-endpoint", HttpStatusCode.NotFound)]
    public async Task ApiResponse_IsMarkedNoStore(string path, HttpStatusCode expectedStatus)
    {
        using WebApplicationFactory<Program> factory = new();
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync(path, testContext.CancellationToken);

        Assert.AreEqual(expectedStatus, response.StatusCode);
        Assert.IsTrue(response.Headers.CacheControl?.NoStore);
    }

    [TestMethod]
    public async Task RateLimitedResponse_IsMarkedNoStore()
    {
        using WebApplicationFactory<Program> factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.UseSetting("RateLimiting:Auth:PermitLimit", "1"));
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage first = await client.PostAsJsonAsync("/api/auth/login", new { }, testContext.CancellationToken);
        using HttpResponseMessage second = await client.PostAsJsonAsync("/api/auth/login", new { }, testContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.BadRequest, first.StatusCode);
        Assert.AreEqual(HttpStatusCode.TooManyRequests, second.StatusCode);
        Assert.IsTrue(second.Headers.CacheControl?.NoStore);
    }

    [TestMethod]
    public async Task ApiResponse_IsMarkedNoStore_WhenLaterMiddlewareClearsTheHeaders()
    {
        using WebApplicationFactory<Program> factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.ConfigureServices(services =>
                services.AddTransient<IStartupFilter, ClearingStartupFilter>()));
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/api/no-such-endpoint", testContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.Gone, response.StatusCode);
        Assert.IsTrue(response.Headers.CacheControl?.NoStore);
    }

    [TestMethod]
    [DataRow("/transactions")]
    [DataRow("/apix")]
    public async Task ResponseOutsideTheApi_IsNotMarked(string path)
    {
        using WebApplicationFactory<Program> factory = new();
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync(path, testContext.CancellationToken);

        Assert.IsNull(response.Headers.CacheControl);
    }

    /// <summary>
    /// Adds a last middleware that clears the response, as an exception handler does, and answers 410.
    /// </summary>
    private sealed class ClearingStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.Run(context =>
            {
                context.Response.Clear();
                context.Response.StatusCode = StatusCodes.Status410Gone;
                return Task.CompletedTask;
            });
        };
    }
}
