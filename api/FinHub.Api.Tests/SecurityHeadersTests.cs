using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace FinHub.Api.Tests;

[TestClass]
public sealed class SecurityHeadersTests(TestContext testContext)
{
    [TestMethod]
    [DataRow("/api/health", HttpStatusCode.OK)]
    [DataRow("/api/profile", HttpStatusCode.Unauthorized)]
    [DataRow("/api/no-such-endpoint", HttpStatusCode.NotFound)]
    [DataRow("/transactions", HttpStatusCode.NotFound)]
    public async Task Response_CarriesTheSecurityHeaders(string path, HttpStatusCode expectedStatus)
    {
        using WebApplicationFactory<Program> factory = new();
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync(path, testContext.CancellationToken);

        Assert.AreEqual(expectedStatus, response.StatusCode);
        AssertCarriesTheSecurityHeaders(response);
    }

    [TestMethod]
    public async Task RateLimitedResponse_CarriesTheSecurityHeaders()
    {
        using WebApplicationFactory<Program> factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.UseSetting("RateLimiting:Auth:PermitLimit", "1"));
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage first = await client.PostAsJsonAsync("/api/auth/login", new { }, testContext.CancellationToken);
        using HttpResponseMessage second = await client.PostAsJsonAsync("/api/auth/login", new { }, testContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.BadRequest, first.StatusCode);
        Assert.AreEqual(HttpStatusCode.TooManyRequests, second.StatusCode);
        AssertCarriesTheSecurityHeaders(second);
    }

    [TestMethod]
    public async Task Response_CarriesTheSecurityHeaders_WhenLaterMiddlewareClearsTheHeaders()
    {
        using WebApplicationFactory<Program> factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.ConfigureServices(services =>
                services.AddTransient<IStartupFilter, ClearingStartupFilter>()));
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/transactions", testContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.Gone, response.StatusCode);
        AssertCarriesTheSecurityHeaders(response);
    }

    [TestMethod]
    [DataRow("Production", "https://finhub.example", "max-age=31536000")]
    [DataRow("Production", "http://finhub.example", null)]
    [DataRow("Development", "https://finhub.example", null)]
    public async Task Response_TellsTheBrowserToKeepToHttps_OnlyOverHttpsOutsideDevelopment(
        string environment,
        string origin,
        string? expected)
    {
        using WebApplicationFactory<Program> factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.UseEnvironment(environment));
        using HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri(origin) });

        using HttpResponseMessage response = await client.GetAsync("/api/health", testContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual(expected, response.Header("Strict-Transport-Security"));
    }

    /// <summary>
    /// A response that is not one of the web app's files has nothing for a browser to load or to frame.
    /// </summary>
    private static void AssertCarriesTheSecurityHeaders(HttpResponseMessage response)
    {
        Assert.AreEqual("nosniff", response.Header("X-Content-Type-Options"));
        Assert.AreEqual("strict-origin-when-cross-origin", response.Header("Referrer-Policy"));
        Assert.AreEqual("default-src 'none'; frame-ancestors 'none'", response.Header("Content-Security-Policy"));
    }
}
