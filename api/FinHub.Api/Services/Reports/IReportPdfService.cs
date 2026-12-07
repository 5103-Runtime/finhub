namespace FinHub.Api.Services.Reports;

/// <summary>
/// Defines PDF generation for financial reports.
/// </summary>
public interface IReportPdfService
{
    /// <summary>
    /// Generates a PDF document for one report.
    /// </summary>
    /// <param name="report">The report data to render.</param>
    /// <param name="context">The report filters and generation time.</param>
    /// <returns>The PDF document bytes.</returns>
    byte[] Generate(Report report, ReportPdfContext context);
}
