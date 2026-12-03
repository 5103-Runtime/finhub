import { apiGet } from "./apiClient";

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
  createdAt: string;
  updatedAt: string;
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
