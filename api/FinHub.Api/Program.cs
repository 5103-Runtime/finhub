using System.Threading.RateLimiting;
using FinHub.Api.Data;
using FinHub.Api.Statements;
using FinHub.Api.Statements.Csv;
using FinHub.Api.Services;
using FinHub.Api.Services.Reports;
using FinHub.Api.Services.Statement;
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

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// API responses carry account data, so no browser or shared cache has a reason to store them.
// The header is set as the response starts, so nothing later in the pipeline can drop it.
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api"))
    {
        context.Response.OnStarting(() =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Task.CompletedTask;
        });
    }

    await next(context);
});

app.UseRateLimiter();

app.UseAuthorization();

app.MapControllers();

app.Run();
