import { apiDelete, apiGet, apiPost, apiPut } from "./apiClient";

/**
 * @brief A statement mapping returned by the administrator API.
 */
export interface StatementMappingResponse {
  bank: string;
  accountType: string;
  match: string[];
  accountTypeColumn: string | null;
  accountTypeValues: string[] | null;
  accountColumn: string | null;
  dateColumn: string;
  dateFormat: string;
  descriptionColumns: string[];
  amountColumn: string;
  invert: boolean;
  balanceColumn: string | null;
  statusColumn: string | null;
  importStatuses: string[] | null;
}

/**
 * @brief Request body used to create or replace a statement mapping.
 */
export type StatementMappingRequest = StatementMappingResponse;

/**
 * @brief Lists every stored statement mapping, ordered by bank and account type.
 * @throws ApiError If the request fails or the caller is not an administrator.
 */
export function getStatementMappings(): Promise<StatementMappingResponse[]> {
  return apiGet<StatementMappingResponse[]>("/api/admin/statement-mappings");
}

/**
 * @brief Creates a statement mapping.
 * @param request The mapping to create.
 * @throws ApiError If the mapping is invalid or one already exists for the bank and account type.
 */
export function createStatementMapping(
  request: StatementMappingRequest,
): Promise<StatementMappingResponse> {
  return apiPost<StatementMappingRequest, StatementMappingResponse>(
    "/api/admin/statement-mappings",
    request,
  );
}

/**
 * @brief Replaces the mapping identified by its current bank and account type.
 * @param bank The current bank key.
 * @param accountType The current account type.
 * @param request The replacement mapping.
 * @throws ApiError If the mapping is invalid, not found, or the replacement key already exists.
 */
export function updateStatementMapping(
  bank: string,
  accountType: string,
  request: StatementMappingRequest,
): Promise<StatementMappingResponse> {
  return apiPut<StatementMappingRequest, StatementMappingResponse>(
    `/api/admin/statement-mappings/${encodeURIComponent(bank)}/${encodeURIComponent(accountType)}`,
    request,
  );
}

/**
 * @brief Deletes the mapping identified by its bank and account type.
 * @throws ApiError If the mapping is not found or the request fails.
 */
export function deleteStatementMapping(
  bank: string,
  accountType: string,
): Promise<void> {
  return apiDelete(
    `/api/admin/statement-mappings/${encodeURIComponent(bank)}/${encodeURIComponent(accountType)}`,
  );
}
