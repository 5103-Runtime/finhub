using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace FinHub.Api.Services.Reports;

/// <summary>
/// Renders financial report data as a PDF document.
/// </summary>
public sealed class ReportPdfService : IReportPdfService
{
    private const float ReportDimensionsWidth = 1.25f;
    private const float CategoryDimensionWidth = 0.85f;
    private const float CurrencyDimensionWidth = 0.4f;
    private const float PenultimateColumnEndWidth = ReportDimensionsWidth + 2f;
    private const float ReportTableWidth = ReportDimensionsWidth + 3f;
    private static readonly CultureInfo CurrencyCulture = CultureInfo.GetCultureInfo("en-CA");
    private static readonly Color BrandInk = Color.FromHex("#202332");
    private static readonly Color BrandBronze = Color.FromHex("#BC9876");

    /// <inheritdoc />
    public byte[] Generate(Report report, ReportPdfContext context)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(context);
        QuestPDF.Settings.License = LicenseType.Community;

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(32);
                page.DefaultTextStyle(style => style.FontSize(9).FontColor(Colors.Grey.Darken3));
                page.Header()
                    .PaddingBottom(8)
                    .Element(header => header
                        .Text("FinHub Financial Report")
                        .FontSize(20)
                        .SemiBold()
                        .FontColor(BrandInk));
                page.Content().Column(column =>
                {
                    column.Spacing(10);
                    AddContext(column, context);
                    AddTotals(column, report);
                    AddMetrics(column, report, context);
                    AddAccountBalances(column, context);
                    AddCategories(column, report);
                    ReportLineAnalysis[] transactions = AnalyzeTransactions(report, context);
                    AddMonths(column, report);
                    AddUnusualPurchases(column, transactions, report.Lines is not null);
                    AddLines(column, report, transactions);
                });
                page.Footer().AlignCenter().Text(text =>
                {
                    text.DefaultTextStyle(style => style.FontSize(8).FontColor(Colors.Grey.Medium));
                    text.Span("Generated ");
                    text.Span(context.GeneratedAt.ToString(
                        "yyyy-MM-dd HH:mm 'UTC'",
                        CultureInfo.InvariantCulture));
                    text.Span("  |  Page ");
                    text.CurrentPageNumber();
                    text.Span(" of ");
                    text.TotalPages();
                });
            });
        }).GeneratePdf();
    }

    /// <summary>
    /// Adds the report period, selected accounts, and amount conventions.
    /// </summary>
    /// <param name="column">The PDF content column.</param>
    /// <param name="context">The report context to display.</param>
    private static void AddContext(ColumnDescriptor column, ReportPdfContext context)
    {
        string period = (context.FromDate, context.ToDate) switch
        {
            (null, null) => "All matching dates",
            (DateOnly fromDate, null) => $"From {FormatDate(fromDate)} onward",
            (null, DateOnly toDate) => $"Through {FormatDate(toDate)}",
            (DateOnly fromDate, DateOnly toDate) =>
                $"{FormatDate(fromDate)} to {FormatDate(toDate)}"
        };
        string accounts = context.Accounts.Count == 0
            ? "None"
            : string.Join(", ", context.Accounts.Select(account => account.AccountName));

        column.Item().Column(details =>
        {
            details.Spacing(2);
            details.Item().Text($"Period: {period}");
            if (!string.IsNullOrWhiteSpace(context.Search))
            {
                details.Item().Text($"Description search: {context.Search}");
            }
            details.Item().Text($"Accounts included: {accounts}");
            details.Item().Text("Currencies are reported separately; no currency conversion is applied.");
            details.Item().Text("Amounts are signed; net is income plus spending.");
            details.Item().Text("Only linked transfers are excluded from totals.");
        });
    }

    /// <summary>
    /// Adds income, spending, and net totals by currency.
    /// </summary>
    /// <param name="column">The PDF content column.</param>
    /// <param name="report">The report whose totals are displayed.</param>
    private static void AddTotals(ColumnDescriptor column, Report report)
    {
        column.Item().Text("Totals").FontSize(14).SemiBold().FontColor(BrandBronze);
        if (report.Totals.Count == 0)
        {
            column.Item().Text(report.Lines is { Count: > 0 }
                ? "Only internal transfers matched; transfers are excluded from totals."
                : "No transactions matched the report filters.");
            return;
        }

        column.Item().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn(ReportDimensionsWidth);
                columns.RelativeColumn();
                columns.RelativeColumn();
                columns.RelativeColumn();
            });
            table.Header(header =>
            {
                header.Cell().Text("Currency").SemiBold();
                header.Cell().AlignRight().Text("Income").SemiBold();
                header.Cell().AlignRight().Text("Spending").SemiBold();
                header.Cell().AlignRight().Text("Net").SemiBold();
            });
            foreach (ReportTotal total in report.Totals)
            {
                table.Cell().Text(total.Currency);
                table.Cell().AlignRight().Text(FormatAmount(total.Income));
                table.Cell().AlignRight().Text(FormatAmount(-total.Spending));
                table.Cell().AlignRight().Text(FormatAmount(total.Net));
            }
        });
    }

    /// <summary>
    /// Adds income, spending, and net totals by category and currency.
    /// </summary>
    /// <param name="column">The PDF content column.</param>
    /// <param name="report">The report whose category totals are displayed.</param>
    private static void AddCategories(ColumnDescriptor column, Report report)
    {
        column.Item().Text("Category totals").FontSize(14).SemiBold().FontColor(BrandBronze);
        if (report.Categories.Count == 0)
        {
            column.Item().Text("No category totals.");
            return;
        }

        column.Item().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn(CategoryDimensionWidth);
                columns.RelativeColumn(CurrencyDimensionWidth);
                columns.RelativeColumn();
                columns.RelativeColumn();
                columns.RelativeColumn();
            });
            table.Header(header =>
            {
                header.Cell().Text("Category").SemiBold();
                header.Cell().Text("Currency").SemiBold();
                header.Cell().AlignRight().Text("Income").SemiBold();
                header.Cell().AlignRight().Text("Spending").SemiBold();
                header.Cell().AlignRight().Text("Net").SemiBold();
            });
            foreach (ReportCategoryTotal category in report.Categories)
            {
                table.Cell().Text(category.CategoryName ?? "Uncategorized");
                table.Cell().Text(category.Currency);
                table.Cell().AlignRight().Text(FormatAmount(category.Income));
                table.Cell().AlignRight().Text(FormatAmount(-category.Spending));
                table.Cell().AlignRight().Text(FormatAmount(category.Net));
            }
        });
    }

    /// <summary>
    /// Adds per-currency metrics derived from the report totals and matching transactions.
    /// </summary>
    /// <param name="column">The PDF content column.</param>
    /// <param name="report">The report used to calculate the metrics.</param>
    /// <param name="context">The date filters used to determine the average period.</param>
    private static void AddMetrics(ColumnDescriptor column, Report report, ReportPdfContext context)
    {
        column.Item().Text("Summary metrics").FontSize(14).SemiBold().FontColor(BrandBronze);
        if (report.Totals.Count == 0)
        {
            column.Item().Text("No summary metrics.");
            return;
        }

        int monthCount = GetMonthCount(report, context);
        ReportLine[] transactions = report.Lines?
            .Where(line => line.TransferId is null)
            .ToArray() ?? [];
        ReportTotal[] totals = report.Totals.ToArray();
        (string Label, Func<ReportTotal, string> Value)[] metrics =
        [
            ("Average monthly income", total => monthCount == 0
                ? "N/A"
                : FormatAmount(total.Income / monthCount)),
            ("Average monthly spending", total => monthCount == 0
                ? "N/A"
                : FormatAmount(-total.Spending / monthCount)),
            ("Savings rate (net / income)", total => total.Income == 0
                ? "N/A"
                : (total.Net / total.Income).ToString("P1", CultureInfo.InvariantCulture)),
            ("Largest spending category", total => FormatLargestCategory(report, total)),
            ("Uncategorized spending share", total => FormatUncategorizedShare(report, total)),
            ("Transactions counted", total => report.Lines is null
                ? "N/A"
                : transactions.Count(line =>
                    string.Equals(line.Currency, total.Currency, StringComparison.OrdinalIgnoreCase))
                    .ToString(CultureInfo.InvariantCulture))
        ];

        column.Item().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                float labelWidth = totals.Length == 1 ? PenultimateColumnEndWidth : 2f;
                columns.RelativeColumn(labelWidth);
                float precedingCurrencyWidth = totals.Length == 1
                    ? 0f
                    : (PenultimateColumnEndWidth - labelWidth) / (totals.Length - 1);
                for (int index = 0; index < totals.Length; index++)
                {
                    columns.RelativeColumn(index == totals.Length - 1
                        ? ReportTableWidth - PenultimateColumnEndWidth
                        : precedingCurrencyWidth);
                }
            });
            table.Header(header =>
            {
                header.Cell().Text("Metric").SemiBold();
                foreach (ReportTotal total in totals)
                {
                    header.Cell().AlignRight().Text(total.Currency).SemiBold();
                }
            });
            foreach ((string label, Func<ReportTotal, string> value) in metrics)
            {
                table.Cell().Text(label);
                foreach (ReportTotal total in totals)
                {
                    table.Cell().AlignRight().Text(value(total));
                }
            }
        });
        string periodNote = monthCount == 0
            ? "Monthly averages are unavailable because there is no measurable period."
            : $"Monthly averages use {monthCount} inclusive calendar month(s); partial months count as full months.";
        column.Item().Text(periodNote);
    }

    /// <summary>
    /// Adds calculated current balances for the selected accounts.
    /// </summary>
    /// <param name="column">The PDF content column.</param>
    /// <param name="context">The selected accounts and their calculated balances.</param>
    private static void AddAccountBalances(ColumnDescriptor column, ReportPdfContext context)
    {
        column.Item().Text("Current calculated balances").FontSize(14).SemiBold().FontColor(BrandBronze);
        if (context.Accounts.Count == 0)
        {
            column.Item().Text("No accounts are included in this report.");
            return;
        }

        column.Item().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn(2);
                columns.RelativeColumn(PenultimateColumnEndWidth - 2f);
                columns.RelativeColumn(ReportTableWidth - PenultimateColumnEndWidth);
            });
            table.Header(header =>
            {
                header.Cell().Text("Account").SemiBold();
                header.Cell().AlignRight().Text("Currency").SemiBold();
                header.Cell().AlignRight().Text("Current balance").SemiBold();
            });
            foreach (ReportAccountSummary account in context.Accounts)
            {
                table.Cell().Text(account.AccountName);
                table.Cell().AlignRight().Text(account.Currency);
                table.Cell().AlignRight().Text(FormatAmount(account.CalculatedBalance));
            }
        });
        column.Item().Text(
            "Calculated from recorded transaction amounts; assumes a zero starting balance and may omit activity not recorded in FinHub.");
    }

    /// <summary>
    /// Adds income, spending, and net totals by month and currency.
    /// </summary>
    /// <param name="column">The PDF content column.</param>
    /// <param name="report">The report whose monthly totals are displayed.</param>
    private static void AddMonths(ColumnDescriptor column, Report report)
    {
        column.Item().Text("Monthly totals").FontSize(14).SemiBold().FontColor(BrandBronze);
        if (report.Months.Count == 0)
        {
            column.Item().Text("No monthly totals.");
            return;
        }

        column.Item().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn(CategoryDimensionWidth);
                columns.RelativeColumn(CurrencyDimensionWidth);
                columns.RelativeColumn();
                columns.RelativeColumn();
                columns.RelativeColumn();
            });
            table.Header(header =>
            {
                header.Cell().Text("Month").SemiBold();
                header.Cell().Text("Currency").SemiBold();
                header.Cell().AlignRight().Text("Income").SemiBold();
                header.Cell().AlignRight().Text("Spending").SemiBold();
                header.Cell().AlignRight().Text("Net").SemiBold();
            });
            foreach (ReportMonthTotal month in report.Months)
            {
                table.Cell().Text(month.Month.ToString("MMM yyyy", CurrencyCulture));
                table.Cell().Text(month.Currency);
                table.Cell().AlignRight().Text(FormatAmount(month.Income));
                table.Cell().AlignRight().Text(FormatAmount(-month.Spending));
                table.Cell().AlignRight().Text(FormatAmount(month.Net));
            }
        });
    }

    /// <summary>
    /// Adds matching unusual-purchase alerts from the existing insight service.
    /// </summary>
    /// <param name="column">The PDF content column.</param>
    /// <param name="transactions">The analyzed non-transfer transactions.</param>
    /// <param name="hasTransactionLines">Whether transaction details were included in the report.</param>
    private static void AddUnusualPurchases(
        ColumnDescriptor column,
        IReadOnlyList<ReportLineAnalysis> transactions,
        bool hasTransactionLines)
    {
        column.Item().Text("Unusual purchases").FontSize(14).SemiBold().FontColor(BrandBronze);
        if (!hasTransactionLines)
        {
            column.Item().Text("Transaction details were not requested; alerts were not checked.");
        }
        else
        {
            ReportLineAnalysis[] unusualPurchases = transactions
                .Where(transaction => transaction.IsUnusualPurchase)
                .OrderByDescending(transaction => Math.Abs(transaction.Line.Amount))
                .ToArray();
            if (unusualPurchases.Length == 0)
            {
                column.Item().Text("No unusual purchases were flagged by your current alert settings.");
            }
            else
            {
                AddLineTable(column, unusualPurchases);
            }
        }

        column.Item().Text(
            "Based on your existing unusual-purchase alerts (default 6-month window); flagged purchases remain included in totals.");
    }

    /// <summary>
    /// Adds the report's transaction rows and any explicitly linked transfer rows.
    /// </summary>
    /// <param name="column">The PDF content column.</param>
    /// <param name="report">The report containing the transaction rows.</param>
    /// <param name="transactions">The analyzed non-transfer transactions.</param>
    private static void AddLines(
        ColumnDescriptor column,
        Report report,
        IReadOnlyList<ReportLineAnalysis> transactions)
    {
        if (report.Lines is null)
        {
            return;
        }

        column.Item().Text("Transactions").FontSize(14).SemiBold().FontColor(BrandBronze);
        ReportLine[] transfers = report.Lines
            .Where(line => line.TransferId is not null)
            .ToArray();
        if (transactions.Count == 0)
        {
            column.Item().Text(transfers.Length == 0
                ? "No transactions matched the report filters."
                : "No non-transfer transactions matched the report filters.");
        }
        else
        {
            AddLineTable(column, transactions);
        }

        if (transfers.Length > 0)
        {
            column.Item()
                .Text("Transfers (excluded from totals)")
                .FontSize(14)
                .SemiBold()
                .FontColor(BrandBronze);
            AddLineTable(column, transfers
                .Select(line => new ReportLineAnalysis(line, false))
                .ToArray());
        }
    }

    /// <summary>
    /// Adds a transaction table, including an alert marker when applicable.
    /// </summary>
    /// <param name="column">The PDF content column.</param>
    /// <param name="transactions">The rows to display.</param>
    private static void AddLineTable(
        ColumnDescriptor column,
        IReadOnlyList<ReportLineAnalysis> transactions)
    {
        column.Item().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn(0.9f);
                columns.RelativeColumn(2);
                columns.RelativeColumn(1.1f);
                columns.RelativeColumn(1.1f);
                columns.RelativeColumn(0.55f);
                columns.RelativeColumn(1.1f);
            });
            table.Header(header =>
            {
                header.Cell().Text("Date").SemiBold();
                header.Cell().Text("Description").SemiBold();
                header.Cell().Text("Account").SemiBold();
                header.Cell().Text("Category").SemiBold();
                header.Cell().Text("Currency").SemiBold();
                header.Cell().AlignRight().Text("Amount").SemiBold();
            });
            foreach (ReportLineAnalysis transaction in transactions)
            {
                ReportLine line = transaction.Line;
                table.Cell().Text(line.TransactionDate.ToString("yyyy-MM-dd", CurrencyCulture));
                table.Cell().Column(description =>
                {
                    description.Item().Text(line.Description);
                    if (transaction.IsUnusualPurchase)
                    {
                        description.Item().Text("Unusual purchase alert")
                            .FontSize(7)
                            .FontColor(BrandBronze);
                    }
                });
                table.Cell().Text(line.AccountName);
                table.Cell().Text(line.CategoryName ?? "Uncategorized");
                table.Cell().Text(line.Currency);
                table.Cell().AlignRight().Text(FormatAmount(line.Amount));
            }
        });
    }

    /// <summary>
    /// Marks report transactions that appear in the existing unusual-purchase insights.
    /// </summary>
    /// <param name="report">The report containing the transaction rows.</param>
    /// <param name="context">The report context containing insight transaction IDs.</param>
    /// <returns>The non-transfer transactions with their alert status.</returns>
    private static ReportLineAnalysis[] AnalyzeTransactions(Report report, ReportPdfContext context)
    {
        ReportLine[] lines = report.Lines?
            .Where(line => line.TransferId is null)
            .ToArray() ?? [];

        return lines.Select(line => new ReportLineAnalysis(
            line,
            context.UnusualPurchaseTransactionIds.Contains(line.TransactionId)))
            .ToArray();
    }

    /// <summary>
    /// Formats the largest categorized spending category and its share of total spending.
    /// </summary>
    /// <param name="report">The report containing category totals.</param>
    /// <param name="total">The currency total used as the percentage denominator.</param>
    /// <returns>The category name and share, or N/A when no spending category exists.</returns>
    private static string FormatLargestCategory(Report report, ReportTotal total)
    {
        if (total.Spending == 0)
        {
            return "N/A";
        }

        ReportCategoryTotal? largestCategory = report.Categories
            .Where(category =>
                category.Spending > 0
                && !string.IsNullOrWhiteSpace(category.CategoryName)
                && !string.Equals(
                    category.CategoryName,
                    "Uncategorized",
                    StringComparison.OrdinalIgnoreCase)
                && string.Equals(category.Currency, total.Currency, StringComparison.OrdinalIgnoreCase))
            .MaxBy(category => category.Spending);
        if (largestCategory is null)
        {
            return "N/A";
        }

        decimal share = largestCategory.Spending / total.Spending;
        return $"{largestCategory.CategoryName} ({share.ToString("P1", CultureInfo.InvariantCulture)})";
    }

    /// <summary>
    /// Formats uncategorized spending as a share of total spending in one currency.
    /// </summary>
    /// <param name="report">The report containing category totals.</param>
    /// <param name="total">The currency total used as the percentage denominator.</param>
    /// <returns>The uncategorized share, or N/A when there is no spending.</returns>
    private static string FormatUncategorizedShare(Report report, ReportTotal total)
    {
        if (total.Spending == 0)
        {
            return "N/A";
        }

        decimal uncategorizedSpending = report.Categories
            .Where(category =>
                category.Spending > 0
                && (category.CategoryName is null
                    || string.Equals(
                        category.CategoryName,
                        "Uncategorized",
                        StringComparison.OrdinalIgnoreCase))
                && string.Equals(category.Currency, total.Currency, StringComparison.OrdinalIgnoreCase))
            .Sum(category => category.Spending);
        decimal share = uncategorizedSpending / total.Spending;
        return share.ToString("P1", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Counts the inclusive calendar months used for report averages.
    /// </summary>
    /// <param name="report">The report containing matching transaction dates.</param>
    /// <param name="context">The selected date range, if specified.</param>
    /// <returns>The number of months, or zero when no measurable period exists.</returns>
    private static int GetMonthCount(Report report, ReportPdfContext context)
    {
        DateOnly[] dates = report.Lines?
            .Where(line => line.TransferId is null)
            .Select(line => line.TransactionDate)
            .ToArray() ?? [];
        DateOnly? start = context.FromDate
            ?? (dates.Length == 0 ? null : dates.Min());
        DateOnly? end = context.ToDate
            ?? (dates.Length == 0 ? null : dates.Max());
        if (start is null || end is null || start > end)
        {
            return 0;
        }

        int firstMonth = start.Value.Year * 12 + start.Value.Month;
        int lastMonth = end.Value.Year * 12 + end.Value.Month;
        return lastMonth - firstMonth + 1;
    }

    /// <summary>
    /// Formats a date in the report's ISO-style date format.
    /// </summary>
    /// <param name="date">The date to format.</param>
    /// <returns>The date in yyyy-MM-dd format.</returns>
    private static string FormatDate(DateOnly date) =>
        date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// Formats an amount with two decimals and no currency symbol.
    /// </summary>
    /// <param name="amount">The signed amount to format.</param>
    /// <returns>The formatted amount.</returns>
    internal static string FormatAmount(decimal amount) =>
        amount.ToString("N2", CurrencyCulture);

    /// <summary>
    /// Holds a transaction and whether an existing unusual-purchase alert applies to it.
    /// </summary>
    /// <param name="Line">The transaction row.</param>
    /// <param name="IsUnusualPurchase">Whether the insight service flagged the transaction.</param>
    private sealed record ReportLineAnalysis(
        ReportLine Line,
        bool IsUnusualPurchase);
}
