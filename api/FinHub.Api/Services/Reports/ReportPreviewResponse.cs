namespace FinHub.Api.Services.Reports;

/// <summary>
/// Provides the report data and context needed to preview the PDF contents in the UI.
/// </summary>
/// <param name="Report">The matching report data.</param>
/// <param name="Context">The filters and account/insight details used by the PDF.</param>
public sealed record ReportPreviewResponse(
    Report Report,
    ReportPdfContext Context);
