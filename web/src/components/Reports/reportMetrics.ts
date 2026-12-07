import type { AccountCurrency } from "@app/services/accountsApi";
import type {
  ReportCategoryTotal,
  ReportPreviewResponse,
  ReportResponse,
  ReportTotal,
} from "@app/services/reportApi";
import { formatSignedCurrency } from "@app/utils/transactions";

/**
 * @brief Gets the styling class for a signed amount.
 * @param amount The amount to classify.
 * @returns The positive, negative, or neutral styling class.
 */
export function getAmountClassName(
  amount: number,
): "is-positive" | "is-negative" | "is-neutral" {
  if (amount > 0) {
    return "is-positive";
  }
  if (amount < 0) {
    return "is-negative";
  }
  return "is-neutral";
}

/**
 * @brief Gets the supported account currency code for report formatting.
 * @param currency The currency reported by the API.
 * @returns The matching account currency code.
 */
export const getCurrencyCode = (currency: string): AccountCurrency =>
  currency === "USD" ? "USD" : "CAD";

/**
 * @brief Calculates the displayed summary metrics for a report.
 * @param report The report data used to calculate the metrics.
 * @param context The date range used to determine monthly averages.
 * @returns The measurable month count and metric rows.
 */
export function getSummaryMetrics(
  report: ReportResponse,
  context: ReportPreviewResponse["context"],
) {
  const monthCount = getReportMonthCount(report, context);
  const transactions = (report.lines ?? []).filter(
    (line) => line.transferId === null,
  );
  const definitions: {
    label: string;
    value: (total: ReportTotal) => string;
  }[] = [
    {
      label: "Average monthly income",
      value: (total) =>
        monthCount === 0
          ? "N/A"
          : formatSignedCurrency(
              total.income / monthCount,
              getCurrencyCode(total.currency),
            ),
    },
    {
      label: "Average monthly spending",
      value: (total) =>
        monthCount === 0
          ? "N/A"
          : formatSignedCurrency(
              -total.spending / monthCount,
              getCurrencyCode(total.currency),
            ),
    },
    {
      label: "Savings rate (net / income)",
      value: (total) =>
        total.income === 0 ? "N/A" : formatPercentage(total.net / total.income),
    },
    {
      label: "Largest spending category",
      value: (total) => getLargestSpendingCategory(report, total),
    },
    {
      label: "Uncategorized spending share",
      value: (total) => getUncategorizedSpendingShare(report, total),
    },
    {
      label: "Transactions counted",
      value: (total) =>
        report.lines === null
          ? "N/A"
          : String(
              transactions.filter(
                (line) =>
                  line.currency.toLowerCase() === total.currency.toLowerCase(),
              ).length,
            ),
    },
  ];

  return {
    monthCount,
    rows: definitions.map(({ label, value }) => ({
      label,
      values: report.totals.map(value),
    })),
  };
}

/**
 * @brief Formats a percentage using the report's display precision.
 * @param value The percentage ratio to format.
 * @returns The formatted percentage.
 */
function formatPercentage(value: number): string {
  return new Intl.NumberFormat("en-CA", {
    style: "percent",
    minimumFractionDigits: 1,
    maximumFractionDigits: 1,
  }).format(value);
}

/**
 * @brief Counts inclusive calendar months across the report's matching dates.
 * @param report The report containing matching transaction dates.
 * @param context The optional date range applied to the report.
 * @returns The inclusive month count, or zero when no period can be measured.
 */
function getReportMonthCount(
  report: ReportResponse,
  context: ReportPreviewResponse["context"],
): number {
  const dates = (report.lines ?? [])
    .filter((line) => line.transferId === null)
    .map((line) => line.transactionDate)
    .sort();
  const start = context.fromDate ?? dates[0];
  const end = context.toDate ?? dates.at(-1);
  if (!start || !end || start > end) {
    return 0;
  }

  const [startYear, startMonth] = start.slice(0, 7).split("-").map(Number);
  const [endYear, endMonth] = end.slice(0, 7).split("-").map(Number);
  return endYear * 12 + endMonth - (startYear * 12 + startMonth) + 1;
}

/**
 * @brief Finds the largest categorized spending group for a currency.
 * @param report The report containing category totals.
 * @param total The currency total used to calculate the category's share.
 * @returns The category and its share, or N/A when there is no eligible spending.
 */
function getLargestSpendingCategory(
  report: ReportResponse,
  total: ReportTotal,
): string {
  if (total.spending === 0) {
    return "N/A";
  }

  let largest: ReportCategoryTotal | undefined;
  for (const category of report.categories) {
    const categoryName = category.categoryName?.trim();
    if (
      category.spending > 0 &&
      categoryName &&
      categoryName.toLowerCase() !== "uncategorized" &&
      category.currency.toLowerCase() === total.currency.toLowerCase() &&
      (!largest || category.spending > largest.spending)
    ) {
      largest = category;
    }
  }

  return largest
    ? `${largest.categoryName} (${formatPercentage(largest.spending / total.spending)})`
    : "N/A";
}

/**
 * @brief Calculates the spending share assigned to uncategorized transactions.
 * @param report The report containing category totals.
 * @param total The currency total used as the denominator.
 * @returns The uncategorized spending share, or N/A when there is no spending.
 */
function getUncategorizedSpendingShare(
  report: ReportResponse,
  total: ReportTotal,
): string {
  if (total.spending === 0) {
    return "N/A";
  }

  const uncategorizedSpending = report.categories
    .filter(
      (category) =>
        category.spending > 0 &&
        (!category.categoryName ||
          category.categoryName.toLowerCase() === "uncategorized") &&
        category.currency.toLowerCase() === total.currency.toLowerCase(),
    )
    .reduce((sum, category) => sum + category.spending, 0);
  return formatPercentage(uncategorizedSpending / total.spending);
}
