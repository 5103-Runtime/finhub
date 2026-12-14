using System.IO.Compression;
using System.Threading.RateLimiting;
using FinHub.Api.Data;
using FinHub.Api.Statements;
using FinHub.Api.Statements.Csv;
using FinHub.Api.Services;
using FinHub.Api.Services.Reports;
using FinHub.Api.Services.Statement;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();
builder.Services.AddHttpClient<FinHub.Api.Services.SupabaseAuthClient>();
builder.Services.AddSingleton(TimeProvider.System);

string dashboardTimeZoneId = builder.Configuration["Dashboard:TimeZone"] ?? "UTC";
TimeZoneInfo dashboardTimeZone;
try
{
    dashboardTimeZone = TimeZoneInfo.FindSystemTimeZoneById(dashboardTimeZoneId);
}
catch (TimeZoneNotFoundException exception)
{
    throw new InvalidOperationException(
        $"Dashboard:TimeZone '{dashboardTimeZoneId}' is not a valid system timezone.",
        exception);
}
catch (InvalidTimeZoneException exception)
{
    throw new InvalidOperationException(
        $"Dashboard:TimeZone '{dashboardTimeZoneId}' is invalid.",
        exception);
}

builder.Services.AddSingleton(dashboardTimeZone);
builder.Services.AddDbContext<FinHubDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Supabase")));
builder.Services.AddScoped<ICategorizationRuleService, CategorizationRuleService>();

builder.Services.AddScoped<IStatementMappingService, StatementMappingService>();
builder.Services.AddScoped<IStatementParser, CsvStatementParser>();
builder.Services.AddScoped<IInsightService, InsightService>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddScoped<IReportPdfService, ReportPdfService>();

// The production values live in appsettings.json; override per environment with RateLimiting__Auth__PermitLimit, RateLimiting__Auth__WindowSeconds,
// RateLimiting__GuestPreview__PermitLimit, and RateLimiting__GuestPreview__WindowSeconds.
IConfigurationSection authRateLimit = builder.Configuration.GetSection("RateLimiting:Auth");
int authPermitLimit = authRateLimit.GetValue<int?>("PermitLimit") is int permits and > 0
    ? permits
    : throw new InvalidOperationException("RateLimiting:Auth:PermitLimit must be a positive integer.");
TimeSpan authWindow = authRateLimit.GetValue<int?>("WindowSeconds") is int seconds and > 0
    ? TimeSpan.FromSeconds(seconds)
    : throw new InvalidOperationException("RateLimiting:Auth:WindowSeconds must be a positive integer.");

IConfigurationSection guestPreviewRateLimit = builder.Configuration.GetSection("RateLimiting:GuestPreview");
int guestPreviewPermitLimit = guestPreviewRateLimit.GetValue<int?>("PermitLimit") is int guestPermits and > 0
    ? guestPermits
    : throw new InvalidOperationException("RateLimiting:GuestPreview:PermitLimit must be a positive integer.");
TimeSpan guestPreviewWindow = guestPreviewRateLimit.GetValue<int?>("WindowSeconds") is int guestSeconds and > 0
    ? TimeSpan.FromSeconds(guestSeconds)
    : throw new InvalidOperationException("RateLimiting:GuestPreview:WindowSeconds must be a positive integer.");

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // Keyed on the TCP peer, which is the proxy once the project is hosted.
    // Before deploying, enable forwarded headers or every user will share one bucket
    // (ASPNETCORE_FORWARDEDHEADERS_ENABLED=true on Azure App Service,
    // or UseForwardedHeaders with the proxy in KnownProxies before UseRateLimiter).
    options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = authPermitLimit,
            Window = authWindow
        }));
    options.OnRejected = async (context, cancellationToken) =>
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter = Math.Ceiling(retryAfter.TotalSeconds).ToString();
        }
        await context.HttpContext.Response.WriteAsJsonAsync(new
        {
            error = "Too many attempts. Please try again later.",
            errorCode = "rate_limited"
        }, cancellationToken);
    };
});

builder.Services.AddSingleton(services =>
    new GuestPreviewRateLimiter(
        guestPreviewPermitLimit,
        guestPreviewWindow,
        services.GetRequiredService<TimeProvider>()));

// A browser that has reached the site over HTTPS is told to keep to it for a year.
builder.Services.AddHsts(options => options.MaxAge = TimeSpan.FromDays(365));

// Compression is used for the web app's files only.
builder.Services.AddResponseCompression(options =>
    options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Append("image/svg+xml"));
builder.Services.Configure<BrotliCompressionProviderOptions>(options => options.Level = CompressionLevel.Optimal);

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

// The headers are set as the response starts, so nothing later in the pipeline can drop them.
app.Use(async (context, next) =>
{
    // Read as the request arrives, before anything later can rewrite the path.
    bool isForTheApi = context.Request.Path.StartsWithSegments("/api");

    context.Response.OnStarting(() =>
    {
        IHeaderDictionary headers = context.Response.Headers;
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";

        // Only the web app's files have anything to load, and they carry their own policy.
        headers.TryAdd("Content-Security-Policy", "default-src 'none'; frame-ancestors 'none'");

        // API responses carry account data, so no browser or shared cache has a reason to store them.
        if (isForTheApi)
        {
            headers.CacheControl = "no-store";
        }

        return Task.CompletedTask;
    });

    await next(context);
});

// An error that nothing else handled is logged, and answered in the same shape as the API's other errors.
app.UseExceptionHandler(handler => handler.Run(context =>
    context.Response.WriteAsJsonAsync(new
    {
        error = "Something went wrong. Please try again.",
        errorCode = "server_error"
    })));

// A deployment carries the built web app in the web root.
// It is served ahead of rate limiting and authorization, which are there for the API.
if (app.Environment.WebRootFileProvider.GetFileInfo("index.html").Exists)
{
    // Only a GET or HEAD that matched no endpoint can be for the web app.
    // Requests under /api never are, so an unknown API path stays a 404.
    static bool IsForTheWebApp(HttpContext context) =>
        (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
        && context.GetEndpoint() is null
        && !context.Request.Path.StartsWithSegments("/api");

    app.UseWhen(IsForTheWebApp, web =>
    {
        web.UseResponseCompression();

        // A path such as /transactions is a route inside the web app, so it gets index.html.
        // A path that names a file never does: a missing file stays a 404.
        // The path is put back afterwards, so anything outside this block sees what was asked for.
        web.Use(async (context, next) =>
        {
            PathString path = context.Request.Path;

            if (!Path.HasExtension(path.Value))
            {
                context.Request.Path = "/index.html";
            }

            try
            {
                await next(context);
            }
            finally
            {
                context.Request.Path = path;
            }
        });

        web.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = context =>
            {
                // A range or condition that cannot be met is answered with an error, not with the file.
                if (context.Context.Response.StatusCode >= StatusCodes.Status400BadRequest)
                {
                    return;
                }

                IHeaderDictionary headers = context.Context.Response.Headers;
                headers.CacheControl = context.Context.Request.Path.StartsWithSegments("/assets")
                    ? "public, max-age=31536000, immutable"
                    : "no-cache";

                // The web app loads its scripts, styles, fonts and data from this origin and nowhere else.
                // Its component library adds styles to the page as it runs, so inline styles are allowed.
                headers.ContentSecurityPolicy =
                    "default-src 'self'; style-src 'self' 'unsafe-inline'; object-src 'none'; base-uri 'none'; "
                    + "form-action 'self'; frame-ancestors 'none'";
            }
        });
    });
}

app.UseRateLimiter();

app.UseAuthorization();

app.MapControllers();

app.Run();
