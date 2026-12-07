import { useEffect, useId, useMemo, useState, type ReactNode } from "react";
import {
  Box,
  Button,
  Card,
  CardContent,
  Collapse,
  Container,
  FormControl,
  InputLabel,
  MenuItem,
  Select,
  TextField,
  Typography,
  IconButton,
  useMediaQuery,
} from "@mui/material";
import { useSearchParams } from "react-router-dom";
import DownloadRounded from "@mui/icons-material/DownloadRounded";
import ExpandMoreRounded from "@mui/icons-material/ExpandMoreRounded";
import FilterListRounded from "@mui/icons-material/FilterListRounded";
import RestartAltRounded from "@mui/icons-material/RestartAltRounded";
import Footer from "@app/components/Footer";
import Navbar from "@app/components/Navbar";
import { PageAlert } from "@app/components/PageAlert/PageAlert";
import {
  getAccounts,
  type AccountCurrency,
  type AccountResponse,
} from "@app/services/accountsApi";
import {
  getCategories,
  type CategoryResponse,
} from "@app/services/categoriesApi";
import { CategoryFilter } from "@app/components/Transactions/CategoryFilter";
import type { CategoryOption } from "@app/components/Transactions/categoryTypes";
import {
  downloadReportPdf,
  getReportPreview,
  type ReportCategoryTotal,
  type ReportPreviewResponse,
  type ReportResponse,
  type ReportTotal,
} from "@app/services/reportApi";
import { getCategoryColor } from "@app/utils/categories";
import { getErrorMessage } from "@app/utils/formErrors";
import { formatSignedCurrency } from "@app/utils/transactions";
import "./Reports.css";

type AmountClassName = "is-positive" | "is-negative" | "is-neutral";
type ReportControlFilterKey =
  | "accountId"
  | "categoryId"
  | "uncategorized"
  | "fromDate"
  | "toDate"
  | "search";

const reportFilterKeys = [
  "accountId",
  "categoryId",
  "uncategorized",
  "fromDate",
  "toDate",
  "minAmount",
  "maxAmount",
  "search",
] as const;

const getAmountClassName = (amount: number): AmountClassName => {
  if (amount > 0) {
    return "is-positive";
  }
  if (amount < 0) {
    return "is-negative";
  }
  return "is-neutral";
};

interface CollapsibleReportCardProps {
  kicker?: string;
  title: string;
  count?: string;
  className?: string;
  heading?: ReactNode;
  expanded?: boolean;
  onExpandedChange?: (expanded: boolean) => void;
  children: ReactNode;
}

function CollapsibleReportCard({
  kicker,
  title,
  count,
  className = "",
  heading,
  expanded: controlledExpanded,
  onExpandedChange,
  children,
}: CollapsibleReportCardProps) {
  const [localExpanded, setLocalExpanded] = useState(true);
  const expanded = controlledExpanded ?? localExpanded;
  const contentId = useId();
  const toggleExpanded = () => {
    const nextExpanded = !expanded;
    if (onExpandedChange) {
      onExpandedChange(nextExpanded);
    } else {
      setLocalExpanded(nextExpanded);
    }
  };

  return (
    <Card className={`reports-card reports-collapsible-card ${className}`}>
      <CardContent>
        <Box className="reports-panel-heading reports-collapsible-heading">
          {heading ?? (
            <Box>
              <Typography className="reports-panel-kicker">{kicker}</Typography>
              <Typography className="reports-section-title">{title}</Typography>
              {count && (
                <Typography className="reports-count">{count}</Typography>
              )}
            </Box>
          )}
          <IconButton
            aria-label={`${expanded ? "Collapse" : "Expand"} ${title}`}
            aria-expanded={expanded}
            aria-controls={contentId}
            className="reports-collapse-button"
            onClick={toggleExpanded}
            size="small"
          >
            <ExpandMoreRounded />
          </IconButton>
        </Box>
        <Collapse in={expanded} timeout="auto" unmountOnExit>
          <Box id={contentId}>{children}</Box>
        </Collapse>
      </CardContent>
    </Card>
  );
}

const getCurrencyCode = (currency: string): AccountCurrency =>
  currency === "USD" ? "USD" : "CAD";

const formatPercentage = (value: number) =>
  new Intl.NumberFormat("en-CA", {
    style: "percent",
    minimumFractionDigits: 1,
    maximumFractionDigits: 1,
  }).format(value);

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

function getSummaryMetrics(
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

export default function Reports() {
  const [searchParams, setSearchParams] = useSearchParams();
  const [accounts, setAccounts] = useState<AccountResponse[]>([]);
  const [categories, setCategories] = useState<CategoryResponse[]>([]);
  const [filterOptionsLoaded, setFilterOptionsLoaded] = useState(false);
  const [reportPreview, setReportPreview] =
    useState<ReportPreviewResponse | null>(null);
  const [categoryMonthExpanded, setCategoryMonthExpanded] = useState(true);
  const [totalCardsExpanded, setTotalCardsExpanded] = useState(true);
  const [loading, setLoading] = useState(true);
  const [downloading, setDownloading] = useState(false);
  const [error, setError] = useState("");
  const accountId = searchParams.get("accountId") ?? "";
  const categoryId = searchParams.get("categoryId") ?? "";
  const fromDate = searchParams.get("fromDate") ?? "";
  const toDate = searchParams.get("toDate") ?? "";
  const search = searchParams.get("search") ?? "";
  const uncategorized = searchParams.get("uncategorized") === "true";
  const minAmount = searchParams.get("minAmount") ?? "";
  const maxAmount = searchParams.get("maxAmount") ?? "";
  const [debouncedSearch, setDebouncedSearch] = useState(search);
  const isMobileLayout = useMediaQuery("(max-width:850px)");

  const filters = useMemo(
    () => ({
      accountId: accountId || undefined,
      categoryId: categoryId || undefined,
      uncategorized: uncategorized || undefined,
      fromDate: fromDate || undefined,
      toDate: toDate || undefined,
      minAmount: minAmount || undefined,
      maxAmount: maxAmount || undefined,
    }),
    [
      accountId,
      categoryId,
      fromDate,
      maxAmount,
      minAmount,
      toDate,
      uncategorized,
    ],
  );
  const categoryOptions = useMemo<CategoryOption[]>(
    () => [
      {
        value: "",
        label: "None",
        color: "var(--color-mist)",
        isEmpty: true,
      },
      ...categories.map((category) => ({
        value: category.id,
        label: category.name,
        color: getCategoryColor(category.name),
        isEmpty: false,
      })),
    ],
    [categories],
  );
  const reportFilters = useMemo(
    () => ({ ...filters, search: debouncedSearch || undefined }),
    [filters, debouncedSearch],
  );
  const downloadFilters = useMemo(
    () => ({ ...filters, search: search || undefined }),
    [filters, search],
  );
  const hasActiveFilters = reportFilterKeys.some((key) =>
    searchParams.has(key),
  );

  useEffect(() => {
    const timer = window.setTimeout(() => setDebouncedSearch(search), 300);
    return () => window.clearTimeout(timer);
  }, [search]);

  useEffect(() => {
    let isCurrentRequest = true;
    Promise.all([getAccounts(), getCategories()])
      .then(([loadedAccounts, loadedCategories]) => {
        if (isCurrentRequest) {
          setAccounts(loadedAccounts);
          setCategories(loadedCategories);
          setFilterOptionsLoaded(true);
        }
      })
      .catch((requestError) => {
        if (isCurrentRequest) {
          setFilterOptionsLoaded(true);
          setError(
            getErrorMessage(requestError, "Unable to load report options."),
          );
        }
      });
    return () => {
      isCurrentRequest = false;
    };
  }, []);

  useEffect(() => {
    let isCurrentRequest = true;
    getReportPreview(reportFilters)
      .then((loadedPreview) => {
        if (isCurrentRequest) {
          setReportPreview(loadedPreview);
        }
      })
      .catch((requestError) => {
        if (isCurrentRequest) {
          setError(getErrorMessage(requestError, "Unable to load the report."));
        }
      })
      .finally(() => {
        if (isCurrentRequest) {
          setLoading(false);
        }
      });
    return () => {
      isCurrentRequest = false;
    };
  }, [reportFilters]);

  const report = reportPreview?.report ?? null;
  const previewContext = reportPreview?.context;
  const summaryMetrics =
    report && previewContext ? getSummaryMetrics(report, previewContext) : null;
  const transactionLines =
    report?.lines?.filter((line) => line.transferId === null) ?? [];
  const transferLines =
    report?.lines?.filter((line) => line.transferId !== null) ?? [];
  const unusualPurchaseIds = new Set(
    previewContext?.unusualPurchaseTransactionIds ?? [],
  );
  const unusualPurchases = transactionLines
    .filter((line) => unusualPurchaseIds.has(line.transactionId))
    .sort((left, right) => Math.abs(right.amount) - Math.abs(left.amount));

  const handleDownload = async () => {
    setDownloading(true);
    setError("");
    try {
      await downloadReportPdf(downloadFilters);
    } catch (requestError) {
      setError(getErrorMessage(requestError, "Unable to download the report."));
    } finally {
      setDownloading(false);
    }
  };

  const changeFilter = (key: ReportControlFilterKey, value: string) => {
    setLoading(true);
    setError("");
    const next = new URLSearchParams(searchParams);
    if (value) {
      next.set(key, value);
    } else {
      next.delete(key);
    }

    if (key === "categoryId" || key === "uncategorized") {
      next.delete(key === "categoryId" ? "uncategorized" : "categoryId");
    }

    setSearchParams(next);
  };

  const clearFilters = () => {
    setLoading(true);
    setError("");
    const next = new URLSearchParams(searchParams);
    for (const key of reportFilterKeys) {
      next.delete(key);
    }
    setSearchParams(next);
  };

  return (
    <Box className="reports-page">
      <Container maxWidth="xl" className="reports-shell">
        <Navbar variant="user" />
        <Box component="main">
          <Box className="reports-header">
            <Box>
              <Typography className="reports-kicker">YOUR FINANCES</Typography>
              <Typography component="h1" className="reports-title">
                Reports
              </Typography>
            </Box>
            <Button
              className="reports-download-button"
              startIcon={<DownloadRounded />}
              onClick={handleDownload}
              disabled={loading || downloading}
            >
              {downloading ? "Preparing PDF..." : "Download PDF"}
            </Button>
          </Box>

          {error && (
            <PageAlert severity="error" onClose={() => setError("")}>
              {error}
            </PageAlert>
          )}

          <Box className="reports-filters">
            <Box className="reports-filter-heading">
              <Box className="reports-filter-heading-copy">
                <FilterListRounded />
                <Box>
                  <Typography className="reports-filter-title">
                    Refine report
                  </Typography>
                </Box>
              </Box>
              <Button
                className="reports-clear-filters"
                startIcon={<RestartAltRounded />}
                onClick={clearFilters}
                disabled={!hasActiveFilters}
              >
                Clear filters
              </Button>
            </Box>
            <Box className="reports-filter-grid">
              <FormControl size="small">
                <InputLabel>Account</InputLabel>
                <Select
                  value={accountId}
                  label="Account"
                  onChange={(event) =>
                    changeFilter("accountId", event.target.value)
                  }
                >
                  <MenuItem value="">All accounts</MenuItem>
                  {accountId &&
                    !accounts.some((account) => account.id === accountId) && (
                      <MenuItem value={accountId} disabled>
                        {filterOptionsLoaded
                          ? "Account unavailable"
                          : "Loading accounts..."}
                      </MenuItem>
                    )}
                  {accounts.map((account) => (
                    <MenuItem key={account.id} value={account.id}>
                      {account.name}
                    </MenuItem>
                  ))}
                </Select>
              </FormControl>
              <Box className="reports-category-filter">
                <CategoryFilter
                  categoryOptions={categoryOptions}
                  selectedCategoryId={categoryId}
                  uncategorized={uncategorized}
                  onChange={changeFilter}
                />
              </Box>
              <TextField
                size="small"
                type="date"
                label="From"
                value={fromDate}
                slotProps={{ inputLabel: { shrink: true } }}
                onChange={(event) =>
                  changeFilter("fromDate", event.target.value)
                }
              />
              <TextField
                size="small"
                type="date"
                label="To"
                value={toDate}
                slotProps={{ inputLabel: { shrink: true } }}
                onChange={(event) => changeFilter("toDate", event.target.value)}
              />
              <TextField
                size="small"
                label="Search descriptions"
                value={search}
                onChange={(event) => changeFilter("search", event.target.value)}
              />
            </Box>
          </Box>

          {loading ? (
            <Typography className="reports-status">
              Loading report...
            </Typography>
          ) : report && previewContext && summaryMetrics ? (
            <>
              <Typography className="reports-section-title reports-top-section-title">
                Totals
              </Typography>
              <Box className="reports-totals">
                {report.totals.map((total) => (
                  <CollapsibleReportCard
                    key={total.currency}
                    title={`${total.currency} net position`}
                    heading={
                      <Box className="reports-total-heading">
                        <Typography className="reports-card-label">
                          {total.currency} SUMMARY
                        </Typography>
                        <Typography className="reports-net-label">
                          NET POSITION
                        </Typography>
                      </Box>
                    }
                    className={`reports-total-card ${getAmountClassName(total.net)}`}
                    expanded={isMobileLayout ? undefined : totalCardsExpanded}
                    onExpandedChange={
                      isMobileLayout ? undefined : setTotalCardsExpanded
                    }
                  >
                    <Typography className="reports-card-value">
                      {formatSignedCurrency(
                        total.net,
                        getCurrencyCode(total.currency),
                      )}
                    </Typography>
                    <Box className="reports-total-breakdown">
                      <Box>
                        <Typography className="reports-breakdown-label">
                          Income
                        </Typography>
                        <Typography
                          className={`reports-breakdown-value ${getAmountClassName(total.income)}`}
                        >
                          {formatSignedCurrency(
                            total.income,
                            getCurrencyCode(total.currency),
                          )}
                        </Typography>
                      </Box>
                      <Box>
                        <Typography className="reports-breakdown-label">
                          Spending
                        </Typography>
                        <Typography
                          className={`reports-breakdown-value ${getAmountClassName(-total.spending)}`}
                        >
                          {formatSignedCurrency(
                            -total.spending,
                            getCurrencyCode(total.currency),
                          )}
                        </Typography>
                      </Box>
                    </Box>
                  </CollapsibleReportCard>
                ))}
                {report.totals.length === 0 && (
                  <Card className="reports-card reports-empty-card">
                    <CardContent>
                      <Typography className="reports-card-label">
                        {transactionLines.length === 0 &&
                        transferLines.length > 0
                          ? "Only internal transfers matched"
                          : "No matching transactions"}
                      </Typography>
                      <Typography className="reports-card-detail">
                        {transactionLines.length === 0 &&
                        transferLines.length > 0
                          ? "Transfers are excluded from totals."
                          : "Try broadening your filters to include more activity."}
                      </Typography>
                    </CardContent>
                  </Card>
                )}
              </Box>

              <CollapsibleReportCard
                kicker="MONTHLY PERFORMANCE"
                title="Summary metrics"
                className="reports-preview-card"
              >
                {report.totals.length === 0 ? (
                  <Typography className="reports-card-detail">
                    No summary metrics.
                  </Typography>
                ) : (
                  <div className="reports-table-scroll">
                    <table className="reports-data-table">
                      <thead>
                        <tr>
                          <th scope="col">Metric</th>
                          {report.totals.map((total) => (
                            <th className="is-numeric" key={total.currency}>
                              {total.currency}
                            </th>
                          ))}
                        </tr>
                      </thead>
                      <tbody>
                        {summaryMetrics.rows.map((row) => (
                          <tr key={row.label}>
                            <th scope="row">{row.label}</th>
                            {row.values.map((value, index) => (
                              <td
                                className="is-numeric"
                                key={`${row.label}-${report.totals[index].currency}`}
                              >
                                {value}
                              </td>
                            ))}
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
                {report.totals.length > 0 && (
                  <Typography className="reports-preview-note">
                    {summaryMetrics.monthCount === 0
                      ? "Monthly averages are unavailable because there is no measurable period."
                      : `Monthly averages use ${summaryMetrics.monthCount} inclusive calendar month(s); partial months count as full months.`}
                  </Typography>
                )}
              </CollapsibleReportCard>

              <CollapsibleReportCard
                kicker="ACCOUNT POSITION"
                title="Current calculated balances"
                className="reports-preview-card"
              >
                {previewContext.accounts.length === 0 ? (
                  <Typography className="reports-card-detail">
                    No accounts are included in this report.
                  </Typography>
                ) : (
                  <div className="reports-table-scroll">
                    <table className="reports-data-table">
                      <thead>
                        <tr>
                          <th scope="col">Account</th>
                          <th className="is-numeric" scope="col">
                            Currency
                          </th>
                          <th className="is-numeric" scope="col">
                            Current balance
                          </th>
                        </tr>
                      </thead>
                      <tbody>
                        {previewContext.accounts.map((account) => (
                          <tr key={account.accountId}>
                            <th scope="row">{account.accountName}</th>
                            <td className="is-numeric">{account.currency}</td>
                            <td
                              className={`is-numeric ${getAmountClassName(account.calculatedBalance)}`}
                            >
                              {formatSignedCurrency(
                                account.calculatedBalance,
                                getCurrencyCode(account.currency),
                              )}
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
                {previewContext.accounts.length > 0 && (
                  <Typography className="reports-preview-note">
                    Calculated from recorded transaction amounts; assumes a zero
                    starting balance and may omit activity not recorded in
                    FinHub.
                  </Typography>
                )}
              </CollapsibleReportCard>

              <Box className="reports-grid">
                <CollapsibleReportCard
                  kicker="SPENDING BREAKDOWN"
                  title="By category"
                  count={`${report.categories.length} groups`}
                  className="reports-table-card"
                  expanded={isMobileLayout ? undefined : categoryMonthExpanded}
                  onExpandedChange={
                    isMobileLayout ? undefined : setCategoryMonthExpanded
                  }
                >
                  {report.categories.length === 0 ? (
                    <Typography className="reports-card-detail">
                      No category totals.
                    </Typography>
                  ) : (
                    <Box className="reports-table">
                      {report.categories.map((category) => (
                        <Box
                          className="reports-table-row"
                          key={`${category.categoryId ?? "uncategorized"}-${category.currency}`}
                        >
                          <Box className="reports-row-copy">
                            <span>
                              {category.categoryName ?? "Uncategorized"}
                            </span>
                            <Typography className="reports-row-meta">
                              {category.currency} · Income{" "}
                              {formatSignedCurrency(
                                category.income,
                                getCurrencyCode(category.currency),
                              )}{" "}
                              · Spent{" "}
                              {formatSignedCurrency(
                                -category.spending,
                                getCurrencyCode(category.currency),
                              )}
                            </Typography>
                          </Box>
                          <strong className={getAmountClassName(category.net)}>
                            {formatSignedCurrency(
                              category.net,
                              getCurrencyCode(category.currency),
                            )}
                          </strong>
                        </Box>
                      ))}
                    </Box>
                  )}
                </CollapsibleReportCard>

                <CollapsibleReportCard
                  kicker="CASH FLOW"
                  title="By month"
                  count={`${report.months.length} periods`}
                  className="reports-table-card"
                  expanded={isMobileLayout ? undefined : categoryMonthExpanded}
                  onExpandedChange={
                    isMobileLayout ? undefined : setCategoryMonthExpanded
                  }
                >
                  {report.months.length === 0 ? (
                    <Typography className="reports-card-detail">
                      No monthly totals.
                    </Typography>
                  ) : (
                    <Box className="reports-table">
                      {report.months.map((month) => (
                        <Box
                          className="reports-table-row"
                          key={`${month.month}-${month.currency}`}
                        >
                          <Box className="reports-row-copy">
                            <span>{month.month.slice(0, 7)}</span>
                            <Typography className="reports-row-meta">
                              {month.currency} · Income{" "}
                              {formatSignedCurrency(
                                month.income,
                                getCurrencyCode(month.currency),
                              )}{" "}
                              · Spent{" "}
                              {formatSignedCurrency(
                                -month.spending,
                                getCurrencyCode(month.currency),
                              )}
                            </Typography>
                          </Box>
                          <strong className={getAmountClassName(month.net)}>
                            {formatSignedCurrency(
                              month.net,
                              getCurrencyCode(month.currency),
                            )}
                          </strong>
                        </Box>
                      ))}
                    </Box>
                  )}
                </CollapsibleReportCard>
              </Box>

              <CollapsibleReportCard
                kicker="EXISTING ALERTS"
                title="Unusual purchases"
                className="reports-preview-card"
              >
                <Typography className="reports-preview-note">
                  Based on your existing unusual-purchase alerts (default
                  6-month window); flagged purchases remain included in totals.
                </Typography>
                {unusualPurchases.length === 0 ? (
                  <Typography className="reports-card-detail">
                    No unusual purchases were flagged by your current alert
                    settings.
                  </Typography>
                ) : (
                  <div className="reports-table-scroll">
                    <table className="reports-data-table">
                      <thead>
                        <tr>
                          <th scope="col">Date</th>
                          <th scope="col">Description</th>
                          <th scope="col">Account</th>
                          <th scope="col">Category</th>
                          <th scope="col">Currency</th>
                          <th className="is-numeric" scope="col">
                            Amount
                          </th>
                        </tr>
                      </thead>
                      <tbody>
                        {unusualPurchases.map((line) => (
                          <tr key={line.transactionId}>
                            <td>{line.transactionDate}</td>
                            <th scope="row">
                              {line.description}
                              <span className="reports-alert-label">
                                Unusual purchase alert
                              </span>
                            </th>
                            <td>{line.accountName}</td>
                            <td>{line.categoryName ?? "Uncategorized"}</td>
                            <td>{line.currency}</td>
                            <td
                              className={`is-numeric ${getAmountClassName(line.amount)}`}
                            >
                              {formatSignedCurrency(
                                line.amount,
                                getCurrencyCode(line.currency),
                              )}
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
              </CollapsibleReportCard>

              <CollapsibleReportCard
                kicker="ACTIVITY"
                title="Transactions"
                count={`${transactionLines.length} records`}
                className="reports-lines-card"
              >
                {transactionLines.length === 0 ? (
                  <Typography className="reports-card-detail">
                    {transferLines.length > 0
                      ? "No non-transfer transactions matched the report filters."
                      : "No transactions matched the report filters."}
                  </Typography>
                ) : (
                  <Box className="reports-lines">
                    {transactionLines.map((line) => (
                      <Box className="reports-line" key={line.transactionId}>
                        <Box>
                          <Typography className="reports-line-description">
                            {line.description}
                          </Typography>
                          {unusualPurchaseIds.has(line.transactionId) && (
                            <Typography className="reports-line-alert">
                              Unusual purchase alert
                            </Typography>
                          )}
                          <Typography className="reports-line-meta">
                            {line.transactionDate} · {line.accountName} ·{" "}
                            {line.categoryName ?? "Uncategorized"}
                          </Typography>
                        </Box>
                        <Typography
                          className={`reports-line-amount ${getAmountClassName(
                            line.amount,
                          )}`}
                        >
                          {formatSignedCurrency(
                            line.amount,
                            getCurrencyCode(line.currency),
                          )}
                        </Typography>
                      </Box>
                    ))}
                  </Box>
                )}
              </CollapsibleReportCard>

              {transferLines.length > 0 && (
                <CollapsibleReportCard
                  kicker="INTERNAL MOVEMENTS"
                  title="Transfers (excluded from totals)"
                  count={`${transferLines.length} records`}
                  className="reports-lines-card"
                >
                  <Box className="reports-lines">
                    {transferLines.map((line) => (
                      <Box className="reports-line" key={line.transactionId}>
                        <Box>
                          <Typography className="reports-line-description">
                            {line.description}
                          </Typography>
                          <Typography className="reports-line-meta">
                            {line.transactionDate} · {line.accountName} ·{" "}
                            {line.categoryName ?? "Uncategorized"}
                          </Typography>
                        </Box>
                        <Typography
                          className={`reports-line-amount ${getAmountClassName(
                            line.amount,
                          )}`}
                        >
                          {formatSignedCurrency(
                            line.amount,
                            getCurrencyCode(line.currency),
                          )}
                        </Typography>
                      </Box>
                    ))}
                  </Box>
                </CollapsibleReportCard>
              )}
            </>
          ) : null}
        </Box>
        <Footer />
      </Container>
    </Box>
  );
}
