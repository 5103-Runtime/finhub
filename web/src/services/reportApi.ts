import { apiGet, apiGetFile } from "./apiClient";

/**
 * @brief Represents filters accepted by the report preview and PDF endpoints.
 */
export interface ReportFilters {
  accountId?: string;
  categoryId?: string;
  uncategorized?: boolean;
  fromDate?: string;
  toDate?: string;
  minAmount?: string;
  maxAmount?: string;
  search?: string;
}

/**
 * @brief Represents income, spending, and net totals for one currency.
 */
export interface ReportTotal {
  currency: string;
  income: number;
  spending: number;
  net: number;
}

/**
 * @brief Represents income, spending, and net totals for one category and currency.
 */
export interface ReportCategoryTotal {
  categoryId: string | null;
  categoryName: string | null;
  currency: string;
  income: number;
  spending: number;
  net: number;
}

/**
 * @brief Represents income, spending, and net totals for one month and currency.
 */
export interface ReportMonthTotal {
  month: string;
  currency: string;
  income: number;
  spending: number;
  net: number;
}

/**
 * @brief Represents one transaction included in a report.
 */
export interface ReportLine {
  transactionId: string;
  transactionDate: string;
  accountId: string;
  accountName: string;
  currency: string;
  categoryId: string | null;
  categoryName: string | null;
  transferId: string | null;
  description: string;
  amount: number;
}

/**
 * @brief Represents aggregated report data and optional transaction details.
 */
export interface ReportResponse {
  totals: ReportTotal[];
  categories: ReportCategoryTotal[];
  months: ReportMonthTotal[];
  lines: ReportLine[] | null;
}

/**
 * @brief Provides report data and context for previewing the generated PDF.
 */
export interface ReportPreviewResponse {
  report: ReportResponse;
  context: {
    fromDate: string | null;
    toDate: string | null;
    search: string | null;
    accounts: {
      accountId: string;
      accountName: string;
      currency: string;
      calculatedBalance: number;
    }[];
    unusualPurchaseTransactionIds: string[];
    generatedAt: string;
  };
}

/**
 * @brief Builds a query string from the given report filters.
 * @param filters The transaction filters to apply.
 * @returns A query string suitable for appending to a URL.
 */
function buildQuery(filters: ReportFilters): string {
  const query = new URLSearchParams();
  for (const [key, value] of Object.entries(filters)) {
    if (value !== undefined && value !== "" && value !== false) {
      query.set(key, String(value));
    }
  }
  return query.toString();
}

/**
 * @brief Loads report data and PDF context for the current filters.
 * @param filters The transaction filters to apply.
 * @returns The report and its preview context.
 */
export function getReportPreview(
  filters: ReportFilters = {},
): Promise<ReportPreviewResponse> {
  return apiGet<ReportPreviewResponse>(
    `/api/reports/preview?${buildQuery(filters)}`,
  );
}

/**
 * @brief Downloads a PDF report for the current filters.
 * @param filters The transaction filters to apply.
 * @returns A promise that resolves after the PDF download is initiated.
 */
export async function downloadReportPdf(
  filters: ReportFilters = {},
): Promise<void> {
  const { blob, filename } = await apiGetFile(
    `/api/reports/pdf?${buildQuery(filters)}`,
  );
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = filename ?? "finhub-report.pdf";
  document.body.appendChild(link);
  link.click();
  link.remove();
  URL.revokeObjectURL(url);
}
