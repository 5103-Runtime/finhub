using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace FinHub.Api.Tests;

[TestClass]
public sealed class UnhandledErrorTests(TestContext testContext)
{
    private const string ExceptionMessage = "A detail that must stay on the server.";

    [TestMethod]
    [DataRow("Development", "/api/anything")]
    [DataRow("Production", "/api/anything")]
    [DataRow("Production", "/anything")]
    public async Task UnhandledError_IsAnsweredInTheApisErrorShape(string environment, string path)
    {
        using WebApplicationFactory<Program> factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder
                .UseEnvironment(environment)
                .ConfigureServices(services => services.AddTransient<IStartupFilter, ThrowingStartupFilter>()));
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync(path, testContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.InternalServerError, response.StatusCode);
        string body = await response.Content.ReadAsStringAsync(testContext.CancellationToken);
        Assert.DoesNotContain(ExceptionMessage, body);
        using JsonDocument json = JsonDocument.Parse(body);
        Assert.AreEqual("Something went wrong. Please try again.", json.RootElement.GetProperty("error").GetString());
        Assert.AreEqual("server_error", json.RootElement.GetProperty("errorCode").GetString());
        Assert.AreEqual("nosniff", response.Header("X-Content-Type-Options"));
        Assert.AreEqual("strict-origin-when-cross-origin", response.Header("Referrer-Policy"));
        Assert.AreEqual("default-src 'none'; frame-ancestors 'none'", response.Header("Content-Security-Policy"));
        Assert.IsTrue(response.Headers.CacheControl?.NoStore);
    }

    /// <summary>
    /// Adds a last middleware that throws, as an endpoint with a bug does.
    /// </summary>
    private sealed class ThrowingStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.Run(_ => throw new InvalidOperationException(ExceptionMessage));
        };
    }
}
