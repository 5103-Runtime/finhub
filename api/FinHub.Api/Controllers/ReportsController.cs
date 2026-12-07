using System.Globalization;
using FinHub.Api.Constants;
using FinHub.Api.DTOs.Transaction;
using FinHub.Api.Services;
using FinHub.Api.Services.Reports;
using Microsoft.AspNetCore.Mvc;

namespace FinHub.Api.Controllers;

/// <summary>
/// Provides report data and PDF exports for the authenticated user.
/// </summary>
/// <param name="authClient">The authentication client.</param>
/// <param name="reportService">The report aggregation service.</param>
/// <param name="insightService">The service that computes existing user-configured insights.</param>
/// <param name="pdfService">The PDF generation service.</param>
/// <param name="timeProvider">The provider used for export timestamps.</param>
[ApiController]
[Route("api/reports")]
public sealed class ReportsController(
    SupabaseAuthClient authClient,
    IReportService reportService,
    IInsightService insightService,
    IReportPdfService pdfService,
    TimeProvider timeProvider) : AuthenticatedControllerBase(authClient)
{
    /// <summary>
    /// Gets a report for the authenticated user.
    /// </summary>
    /// <param name="filtersQuery">The transaction filters.</param>
    /// <param name="includeLines">Whether transaction detail lines are included.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The computed report.</returns>
    [HttpGet]
    public async Task<ActionResult<Report>> Get(
        [FromQuery] TransactionFiltersQuery filtersQuery,
        [FromQuery] bool includeLines = true,
        CancellationToken cancellationToken = default)
    {
        (Guid? userId, ActionResult? failure) = await ResolveCurrentUserAsync(cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        TransactionFilters filters = filtersQuery.ToFilters();
        if (filters.Validate() is (string error, string errorCode))
        {
            return BadRequest(new { error, errorCode });
        }

        Report report = await reportService.GetReportAsync(
            userId!.Value,
            filters,
            includeLines,
            cancellationToken);
        return Ok(report);
    }

    /// <summary>
    /// Gets the report data and context shown in the PDF for the authenticated user.
    /// </summary>
    /// <param name="filtersQuery">The transaction filters.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The report and the context required to preview its PDF contents.</returns>
    [HttpGet("preview")]
    public async Task<ActionResult<ReportPreviewResponse>> Preview(
        [FromQuery] TransactionFiltersQuery filtersQuery,
        CancellationToken cancellationToken = default)
    {
        (Guid? userId, ActionResult? failure) = await ResolveCurrentUserAsync(cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        TransactionFilters filters = filtersQuery.ToFilters();
        if (filters.Validate() is (string error, string errorCode))
        {
            return BadRequest(new { error, errorCode });
        }

        Report report = await reportService.GetReportAsync(
            userId!.Value,
            filters,
            includeLines: true,
            cancellationToken);
        ReportPdfContext context = await BuildPdfContextAsync(
            userId.Value,
            filters,
            cancellationToken);
        return Ok(new ReportPreviewResponse(report, context));
    }

    /// <summary>
    /// Downloads a PDF report for the authenticated user.
    /// </summary>
    /// <param name="filtersQuery">The transaction filters.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A PDF file containing the report.</returns>
    [HttpGet("pdf")]
    public async Task<IActionResult> DownloadPdf(
        [FromQuery] TransactionFiltersQuery filtersQuery,
        CancellationToken cancellationToken)
    {
        (Guid? userId, ActionResult? failure) = await ResolveCurrentUserAsync(cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        TransactionFilters filters = filtersQuery.ToFilters();
        if (filters.Validate() is (string error, string errorCode))
        {
            return BadRequest(new { error, errorCode });
        }

        Report report = await reportService.GetReportAsync(
            userId!.Value,
            filters,
            includeLines: true,
            cancellationToken);
        ReportPdfContext context = await BuildPdfContextAsync(
            userId.Value,
            filters,
            cancellationToken);
        string timestamp = context.GeneratedAt.ToString(
            "yyyy-MM-dd-HHmmssfff'Z'",
            CultureInfo.InvariantCulture);
        byte[] pdf = pdfService.Generate(report, context);
        return File(pdf, "application/pdf", $"finhub-report-{timestamp}.pdf");
    }

    /// <summary>
    /// Builds the shared account, insight, and filter context used by the preview and PDF.
    /// </summary>
    /// <param name="userId">The owner of the report.</param>
    /// <param name="filters">The filters applied to the report.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The report context for the current time.</returns>
    private async Task<ReportPdfContext> BuildPdfContextAsync(
        Guid userId,
        TransactionFilters filters,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<ReportAccountSummary> accounts =
            await reportService.GetAccountSummariesAsync(
                userId,
                filters,
                cancellationToken);
        IReadOnlyList<Insight> insights = await insightService.GetInsightsAsync(
            userId,
            InsightService.DefaultMonths,
            cancellationToken);
        HashSet<Guid> unusualPurchaseTransactionIds = insights
            .Where(insight => insight.InsightType == InsightTypes.UnusualPurchase)
            .Select(insight => insight.TransactionId)
            .OfType<Guid>()
            .ToHashSet();
        string? search = string.IsNullOrWhiteSpace(filters.Search)
            ? null
            : filters.Search.Trim();

        return new ReportPdfContext(
            filters.FromDate,
            filters.ToDate,
            search,
            accounts,
            unusualPurchaseTransactionIds,
            timeProvider.GetUtcNow());
    }
}
