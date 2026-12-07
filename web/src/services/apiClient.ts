/**
 * @brief Represents an error returned from an API request.
 */
export class ApiError extends Error {
  status: number;
  errorCode?: string;
  fieldErrors?: Record<string, string[]>;

  constructor(
    status: number,
    message: string,
    errorCode?: string,
    fieldErrors?: Record<string, string[]>,
  ) {
    super(message);
    this.name = "ApiError";
    this.status = status;
    this.errorCode = errorCode;
    this.fieldErrors = fieldErrors;
  }
}

/**
 * @brief Represents the structure of an error response body returned from an API request.
 */
interface ErrorBody {
  error?: string;
  errorCode?: string;
  title?: string;
  detail?: string;
  errors?: Record<string, string[]>;
}

/**
 * @brief Parses an unsuccessful API response into the shared API error type.
 * @param response The unsuccessful response to inspect.
 * @returns The API error represented by the response body and status.
 */
async function getApiError(response: Response): Promise<ApiError> {
  const data = (await response.json().catch(() => null)) as ErrorBody | null;
  const firstFieldError = data?.errors
    ? Object.values(data.errors)[0]?.[0]
    : undefined;

  return new ApiError(
    response.status,
    data?.error ??
      firstFieldError ??
      data?.detail ??
      data?.title ??
      `Request failed (${response.status})`,
    data?.errorCode,
    data?.errors,
  );
}

const refreshExcludedPaths = new Set([
  "/api/auth/login",
  "/api/auth/register",
  "/api/auth/refresh",
  "/api/auth/logout",
  "/api/auth/forgot-password",
  "/api/auth/reset-password",
]);

/**
 * @brief Refreshes the current session when a request receives an authorization failure.
 * @returns Whether the refresh succeeded.
 */
async function refreshSession(): Promise<boolean> {
  try {
    await sendRequest<undefined, void>(
      "/api/auth/refresh",
      "POST",
      undefined,
      false,
    );
    return true;
  } catch (refreshError) {
    if (refreshError instanceof ApiError) {
      return false;
    }
    throw refreshError;
  }
}

/**
 * Sends an authenticated JSON request and transparently retries once after
 * refreshing the session when the server returns 401 Unauthorized.
 * @param path The API endpoint path to send the request to.
 * @param method The HTTP method to use for the request.
 * @param body The request body to send, when the endpoint accepts a body.
 * @param allowRefresh Whether to attempt a session refresh after a 401 response.
 * @returns A promise that resolves to the parsed response body, or undefined for a 204 response.
 * @throws ApiError When the network request fails or the API returns a non-success response.
 */
async function sendRequest<TBody, TResponse>(
  path: string,
  method: "GET" | "POST" | "PUT" | "PATCH" | "DELETE",
  body?: TBody,
  allowRefresh = true,
): Promise<TResponse> {
  const isForm = body instanceof FormData;

  let res: Response;
  try {
    res = await fetch(path, {
      method,
      credentials: "include",
      headers:
        body === undefined || isForm
          ? undefined
          : { "Content-Type": "application/json" },
      body:
        body === undefined
          ? undefined
          : isForm
            ? (body as FormData)
            : JSON.stringify(body),
    });
  } catch {
    throw new ApiError(
      0,
      "Could not reach the server. Please try again.",
      "network_error",
    );
  }

  if (res.status === 401 && allowRefresh && !refreshExcludedPaths.has(path)) {
    if (await refreshSession()) {
      return sendRequest<TBody, TResponse>(path, method, body, false);
    }
  }

  if (!res.ok) {
    throw await getApiError(res);
  }

  if (res.status === 204) {
    return undefined as TResponse;
  }

  return (await res.json()) as TResponse;
}

/**
 * Sends an authenticated GET request to the specified path.
 * @param path The API endpoint path to send the request to.
 * @returns A promise that resolves to the parsed response body.
 * @throws ApiError When the network request fails or the API returns a non-success response.
 */
export function apiGet<TResponse>(path: string): Promise<TResponse> {
  return sendRequest<undefined, TResponse>(path, "GET");
}

/**
 * Sends an authenticated GET request for a file and retries once after refreshing
 * the session when the server returns 401 Unauthorized.
 * @param path The API endpoint path to send the request to.
 * @returns The file blob and optional response filename.
 * @throws ApiError When the network request fails or the API returns a non-success response.
 */
export async function apiGetFile(
  path: string,
): Promise<{ blob: Blob; filename?: string }> {
  const fetchResponse = async () => {
    try {
      return await fetch(path, { credentials: "include" });
    } catch {
      throw new ApiError(
        0,
        "Could not reach the server. Please try again.",
        "network_error",
      );
    }
  };

  let response = await fetchResponse();
  if (
    response.status === 401 &&
    !refreshExcludedPaths.has(path) &&
    (await refreshSession())
  ) {
    response = await fetchResponse();
  }

  if (!response.ok) {
    throw await getApiError(response);
  }

  const disposition = response.headers.get("Content-Disposition");
  const filename = disposition?.match(/filename="?([^";]+)"?/i)?.[1];
  return { blob: await response.blob(), filename };
}

/**
 * Sends an authenticated POST request to the specified path with a JSON body.
 * @param path The API endpoint path to send the request to.
 * @param body The request body to send with the request.
 * @returns A promise that resolves to the parsed response body, or undefined for a 204 response.
 * @throws ApiError When the network request fails or the API returns a non-success response.
 */
export function apiPost<TBody, TResponse>(
  path: string,
  body: TBody,
): Promise<TResponse> {
  return sendRequest<TBody, TResponse>(path, "POST", body);
}

/**
 * Sends an authenticated multipart/form-data POST request, such as a file upload.
 * @param path The API endpoint path to send the request to.
 * @param form The form fields and files to send.
 * @returns A promise that resolves to the parsed response body.
 * @throws ApiError When the network request fails or the API returns a non-success response.
 */
export function apiPostForm<TResponse>(
  path: string,
  form: FormData,
): Promise<TResponse> {
  return sendRequest<FormData, TResponse>(path, "POST", form);
}

/**
 * Sends an authenticated PUT request to the specified path with a JSON body.
 * @param path The API endpoint path to send the request to.
 * @param body The request body to send with the request.
 * @returns A promise that resolves to the parsed response body, or undefined for a 204 response.
 * @throws ApiError When the network request fails or the API returns a non-success response.
 */
export function apiPut<TBody, TResponse>(
  path: string,
  body: TBody,
): Promise<TResponse> {
  return sendRequest<TBody, TResponse>(path, "PUT", body);
}

/**
 * Sends an authenticated PATCH request to the specified path with a JSON body.
 * @param path The API endpoint path to send the request to.
 * @param body The request body to send with the request.
 * @returns A promise that resolves to the parsed response body, or undefined for a 204 response.
 * @throws ApiError When the network request fails or the API returns a non-success response.
 */
export function apiPatch<TBody, TResponse>(
  path: string,
  body: TBody,
): Promise<TResponse> {
  return sendRequest<TBody, TResponse>(path, "PATCH", body);
}

/**
 * Sends an authenticated DELETE request to the specified path.
 * @param path The API endpoint path to send the request to.
 * @returns A promise that resolves when the resource has been deleted.
 * @throws ApiError When the network request fails or the API returns a non-success response.
 */
export function apiDelete(path: string): Promise<void> {
  return sendRequest<undefined, void>(path, "DELETE");
}
