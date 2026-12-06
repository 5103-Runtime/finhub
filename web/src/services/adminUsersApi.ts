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
 * Retrieves the users available to administrators.
 * @param sortBy The optional field used to sort the users.
 * @param sortOrder The sort direction.
 * @returns A promise containing the users.
 * @throws ApiError If the request fails or the caller is not an administrator.
 */
export function getAdminUsers(
  sortBy: AdminUserSortField = "createdAt",
  sortOrder: AdminUserSortOrder = "desc",
) {
  const query = new URLSearchParams({ sortBy, sortOrder });
  return apiGet<AdminUserResponse[]>(`/api/admin/users?${query.toString()}`);
}
