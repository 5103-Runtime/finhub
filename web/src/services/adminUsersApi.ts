import { apiGet, apiPatch } from "./apiClient";

export type AdminUserSortField =
  | "email"
  | "firstName"
  | "lastName"
  | "preferredName"
  | "role"
  | "createdAt"
  | "updatedAt";

export type AdminUserSortOrder = "asc" | "desc";

/**
 * @brief Represents a user returned by the administrator users API.
 */
export interface AdminUserResponse {
  id: string;
  email: string | null;
  firstName: string | null;
  lastName: string | null;
  preferredName: string | null;
  dateOfBirth: string | null;
  role: string;
  isEnabled: boolean;
  createdAt: string;
  updatedAt: string;
}

/**
 * @brief Represents a paginated list of administrator user records and counts.
 */
export interface AdminUserPageResponse {
  items: AdminUserResponse[];
  totalCount: number;
  userCount: number;
  administratorCount: number;
  page: number;
  pageSize: number;
}

/**
 * @brief Defines optional sorting, paging, and search parameters for retrieving administrator users.
 */
export interface GetAdminUsersOptions {
  sortBy?: AdminUserSortField;
  sortOrder?: AdminUserSortOrder;
  page?: number;
  pageSize?: number;
  search?: string;
}

/**
 * Updates whether an application user's account is enabled.
 * @param id The user ID.
 * @param isEnabled Whether the account should be enabled.
 * @returns A promise containing the updated user.
 * @throws ApiError If the request fails or the caller is not an administrator.
 */
export function updateAdminUserStatus(id: string, isEnabled: boolean) {
  return apiPatch<{ isEnabled: boolean }, AdminUserResponse>(
    `/api/admin/users/${id}`,
    { isEnabled },
  );
}

/**
 * Retrieves a page of users available to administrators.
 * @param options The sorting, paging, and search options.
 * @returns A promise containing the users and paging metadata.
 * @throws ApiError If the request fails or the caller is not an administrator.
 */
export function getAdminUsers(options: GetAdminUsersOptions = {}) {
  const {
    sortBy = "createdAt",
    sortOrder = "desc",
    page = 0,
    pageSize = 25,
    search,
  } = options;
  const query = new URLSearchParams({
    sortBy,
    sortOrder,
    page: String(page),
    pageSize: String(pageSize),
  });
  if (search?.trim()) {
    query.set("search", search.trim());
  }
  return apiGet<AdminUserPageResponse>(`/api/admin/users?${query.toString()}`);
}
