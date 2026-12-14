using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;

namespace FinHub.Api.Tests;

[TestClass]
public sealed class WebAppTests(TestContext testContext)
{
    private const string IndexHtml = "<!doctype html><title>FinHub</title>";

    [TestMethod]
    [DataRow("/")]
    [DataRow("/transactions")]
    [DataRow("/admin/users")]
    [DataRow("/apiary")]
    public async Task Get_ReturnsTheWebApp_ForARouteInsideIt(string path)
    {
        using WebRoot webRoot = WebRoot.WithWebApp();
        using WebApplicationFactory<Program> factory = WithWebRoot(webRoot);
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync(path, testContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.AreEqual(IndexHtml, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        Assert.AreEqual("no-cache", response.Headers.CacheControl?.ToString());
    }

    [TestMethod]
    public async Task Head_ReturnsTheWebAppHeaders_WithoutABody()
    {
        using WebRoot webRoot = WebRoot.WithWebApp();
        using WebApplicationFactory<Program> factory = WithWebRoot(webRoot);
        using HttpClient client = factory.CreateClient();
        using HttpRequestMessage request = new(HttpMethod.Head, "/transactions");

        using HttpResponseMessage response = await client.SendAsync(request, testContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.AreEqual(IndexHtml.Length, response.Content.Headers.ContentLength);
        Assert.AreEqual(string.Empty, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
    }

    [TestMethod]
    [DataRow("/assets/app-abc123.js", "text/javascript", "public, max-age=31536000, immutable")]
    [DataRow("/favicon.svg", "image/svg+xml", "no-cache")]
    public async Task Get_ReturnsAFile_WithTheCachePolicyForItsFolder(string path, string mediaType, string cacheControl)
    {
        using WebRoot webRoot = WebRoot.WithWebApp();
        using WebApplicationFactory<Program> factory = WithWebRoot(webRoot);
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync(path, testContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual(mediaType, response.Content.Headers.ContentType?.MediaType);
        Assert.AreEqual(cacheControl, response.Headers.CacheControl?.ToString());
    }

    [TestMethod]
    [DataRow("/")]
    [DataRow("/transactions")]
    [DataRow("/assets/app-abc123.js")]
    [DataRow("/favicon.svg")]
    public async Task Get_ReturnsTheWebAppFiles_WithTheirSecurityHeaders(string path)
    {
        using WebRoot webRoot = WebRoot.WithWebApp();
        using WebApplicationFactory<Program> factory = WithWebRoot(webRoot);
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync(path, testContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("nosniff", response.Header("X-Content-Type-Options"));
        Assert.AreEqual("strict-origin-when-cross-origin", response.Header("Referrer-Policy"));
        Assert.AreEqual(
            "default-src 'self'; style-src 'self' 'unsafe-inline'; object-src 'none'; base-uri 'none'; "
            + "form-action 'self'; frame-ancestors 'none'",
            response.Header("Content-Security-Policy"));
    }

    [TestMethod]
    public async Task Get_KeepsAFilesHeaders_WhenTheBrowsersCopyIsStillCurrent()
    {
        using WebRoot webRoot = WebRoot.WithWebApp();
        using WebApplicationFactory<Program> factory = WithWebRoot(webRoot);
        using HttpClient client = factory.CreateClient();
        using HttpResponseMessage first = await client.GetAsync("/assets/app-abc123.js", testContext.CancellationToken);
        using HttpRequestMessage request = new(HttpMethod.Get, "/assets/app-abc123.js");
        request.Headers.IfNoneMatch.Add(first.Headers.ETag!);

        using HttpResponseMessage response = await client.SendAsync(request, testContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.NotModified, response.StatusCode);
        Assert.AreEqual("public, max-age=31536000, immutable", response.Headers.CacheControl?.ToString());
        Assert.AreEqual(
            "default-src 'self'; style-src 'self' 'unsafe-inline'; object-src 'none'; base-uri 'none'; "
            + "form-action 'self'; frame-ancestors 'none'",
            response.Header("Content-Security-Policy"));
    }

    [TestMethod]
    [DataRow("Range", "bytes=999999-", HttpStatusCode.RequestedRangeNotSatisfiable)]
    [DataRow("If-Match", "\"no-such-version\"", HttpStatusCode.PreconditionFailed)]
    public async Task Get_DoesNotSendAFilesHeaders_WhenTheRequestForItFails(
        string header,
        string value,
        HttpStatusCode expectedStatus)
    {
        using WebRoot webRoot = WebRoot.WithWebApp();
        using WebApplicationFactory<Program> factory = WithWebRoot(webRoot);
        using HttpClient client = factory.CreateClient();
        using HttpRequestMessage request = new(HttpMethod.Get, "/assets/app-abc123.js");
        request.Headers.Add(header, value);

        using HttpResponseMessage response = await client.SendAsync(request, testContext.CancellationToken);

        Assert.AreEqual(expectedStatus, response.StatusCode);
        Assert.IsNull(response.Headers.CacheControl);
        Assert.AreEqual("default-src 'none'; frame-ancestors 'none'", response.Header("Content-Security-Policy"));
    }

    [TestMethod]
    [DataRow("/transactions", "br")]
    [DataRow("/assets/app-abc123.js", "br")]
    [DataRow("/favicon.svg", "br")]
    [DataRow("/assets/app-abc123.js", "gzip")]
    public async Task Get_CompressesTheWebApp_WhenTheClientAcceptsIt(string path, string encoding)
    {
        using WebRoot webRoot = WebRoot.WithWebApp();
        using WebApplicationFactory<Program> factory = WithWebRoot(webRoot);
        using HttpClient client = factory.CreateClient(Https);
        using HttpRequestMessage request = new(HttpMethod.Get, path);
        request.Headers.AcceptEncoding.ParseAdd(encoding);

        using HttpResponseMessage response = await client.SendAsync(request, testContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual(encoding, response.Content.Headers.ContentEncoding.Single());
        Assert.Contains("Accept-Encoding", response.Headers.Vary);
    }

    [TestMethod]
    public async Task Get_DoesNotCompressAnApiResponse()
    {
        using WebRoot webRoot = WebRoot.WithWebApp();
        using WebApplicationFactory<Program> factory = WithWebRoot(webRoot);
        using HttpClient client = factory.CreateClient();
        using HttpRequestMessage request = new(HttpMethod.Get, "/api/profile");
        request.Headers.AcceptEncoding.ParseAdd("br");

        using HttpResponseMessage response = await client.SendAsync(request, testContext.CancellationToken);

        Assert.AreEqual("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.IsEmpty(response.Content.Headers.ContentEncoding);
    }

    [TestMethod]
    public async Task Get_LeavesAnEndpointOutsideTheApiAlone()
    {
        // The test host runs as Development, where the OpenAPI document is the one endpoint outside /api.
        using WebRoot webRoot = WebRoot.WithWebApp();
        using WebApplicationFactory<Program> factory = WithWebRoot(webRoot);
        using HttpClient client = factory.CreateClient();
        using HttpRequestMessage request = new(HttpMethod.Get, "/openapi/v1.json");
        request.Headers.AcceptEncoding.ParseAdd("br");

        using HttpResponseMessage response = await client.SendAsync(request, testContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.IsEmpty(response.Content.Headers.ContentEncoding);
    }

    [TestMethod]
    [DataRow("GET", "/transactions", HttpStatusCode.OK)]
    [DataRow("HEAD", "/transactions", HttpStatusCode.OK)]
    [DataRow("POST", "/transactions", HttpStatusCode.NotFound)]
    [DataRow("DELETE", "/admin/users", HttpStatusCode.NotFound)]
    public async Task Send_EndsWithThePathItCameInWith(string method, string path, HttpStatusCode expectedStatus)
    {
        using WebRoot webRoot = WebRoot.WithWebApp();
        PathAfterPipeline seen = new();
        using WebApplicationFactory<Program> factory = WithWebRoot(webRoot, services =>
            services.AddSingleton<IStartupFilter>(seen));
        using HttpClient client = factory.CreateClient();
        using HttpRequestMessage request = new(new HttpMethod(method), path);

        using HttpResponseMessage response = await client.SendAsync(request, testContext.CancellationToken);

        Assert.AreEqual(expectedStatus, response.StatusCode);
        Assert.AreEqual(path, seen.Path);
    }

    [TestMethod]
    public async Task Get_DoesNotCountTheWebAppAgainstARateLimit()
    {
        // The API has no limiter over every request. The test adds one that lets a single request through,
        // to show that the web app is served ahead of rate limiting.
        using WebRoot webRoot = WebRoot.WithWebApp();
        using WebApplicationFactory<Program> factory = WithWebRoot(webRoot, services =>
            services.Configure<RateLimiterOptions>(options =>
                options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(_ =>
                    RateLimitPartition.GetFixedWindowLimiter("all", _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 1,
                        Window = TimeSpan.FromMinutes(1)
                    }))));
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage page = await client.GetAsync("/transactions", testContext.CancellationToken);
        using HttpResponseMessage script = await client.GetAsync("/assets/app-abc123.js", testContext.CancellationToken);
        using HttpResponseMessage first = await client.GetAsync("/api/health", testContext.CancellationToken);
        using HttpResponseMessage second = await client.GetAsync("/api/health", testContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.OK, page.StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, script.StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, first.StatusCode);
        Assert.AreEqual(HttpStatusCode.TooManyRequests, second.StatusCode);
    }

    [TestMethod]
    [DataRow("GET", "/assets/missing.js", HttpStatusCode.NotFound)]
    [DataRow("POST", "/transactions", HttpStatusCode.NotFound)]
    [DataRow("GET", "/api", HttpStatusCode.NotFound)]
    [DataRow("GET", "/api/unknown", HttpStatusCode.NotFound)]
    [DataRow("POST", "/api/unknown", HttpStatusCode.NotFound)]
    [DataRow("POST", "/api/health", HttpStatusCode.MethodNotAllowed)]
    [DataRow("GET", "/api/health", HttpStatusCode.OK)]
    public async Task Send_DoesNotAnswerWithTheWebApp(string method, string path, HttpStatusCode expectedStatus)
    {
        using WebRoot webRoot = WebRoot.WithWebApp();
        using WebApplicationFactory<Program> factory = WithWebRoot(webRoot);
        using HttpClient client = factory.CreateClient();
        using HttpRequestMessage request = new(new HttpMethod(method), path);

        using HttpResponseMessage response = await client.SendAsync(request, testContext.CancellationToken);

        Assert.AreEqual(expectedStatus, response.StatusCode);
        Assert.AreEqual(string.Empty, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        Assert.AreEqual("default-src 'none'; frame-ancestors 'none'", response.Header("Content-Security-Policy"));
    }

    [TestMethod]
    [DataRow("/", HttpStatusCode.NotFound)]
    [DataRow("/transactions", HttpStatusCode.NotFound)]
    [DataRow("/api/health", HttpStatusCode.OK)]
    public async Task Get_ServesOnlyTheApi_WhenNoWebAppIsDeployed(string path, HttpStatusCode expectedStatus)
    {
        using WebRoot webRoot = WebRoot.Empty();
        using WebApplicationFactory<Program> factory = WithWebRoot(webRoot);
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync(path, testContext.CancellationToken);

        Assert.AreEqual(expectedStatus, response.StatusCode);
    }

    /// <summary>
    /// A deployment is reached over HTTPS, where a response is compressed only if it opts in, as a static file does.
    /// </summary>
    private static WebApplicationFactoryClientOptions Https => new() { BaseAddress = new Uri("https://localhost") };

    private static WebApplicationFactory<Program> WithWebRoot(
        WebRoot webRoot,
        Action<IServiceCollection>? configureServices = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseWebRoot(webRoot.Path);

            if (configureServices is not null)
            {
                builder.ConfigureServices(configureServices);
            }
        });

    /// <summary>
    /// Sits outside the whole pipeline, where request logging would, and keeps the path the request ended with.
    /// </summary>
    private sealed class PathAfterPipeline : IStartupFilter
    {
        public string? Path { get; private set; }

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                await nextMiddleware(context);
                Path = context.Request.Path.Value;
            });

            next(app);
        };
    }

    /// <summary>
    /// A temporary web root that is deleted when the test ends.
    /// </summary>
    private sealed class WebRoot : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("finhub-web-");

        public string Path => _directory.FullName;

        public static WebRoot Empty() => new();

        public static WebRoot WithWebApp()
        {
            WebRoot webRoot = new();
            webRoot._directory.CreateSubdirectory("assets");
            File.WriteAllText(System.IO.Path.Combine(webRoot.Path, "index.html"), IndexHtml);
            File.WriteAllText(System.IO.Path.Combine(webRoot.Path, "assets", "app-abc123.js"), "console.log(1);");
            File.WriteAllText(System.IO.Path.Combine(webRoot.Path, "favicon.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\"/>");
            return webRoot;
        }

        public void Dispose() => _directory.Delete(recursive: true);
    }
}
