namespace FinHub.Api.DTOs.Admin;

/// <summary>
/// A page of application users returned to administrators.
/// </summary>
/// <param name="Items">The users on the requested page.</param>
/// <param name="TotalCount">The number of users matching the query.</param>
/// <param name="UserCount">The number of matching users with the user role.</param>
/// <param name="AdministratorCount">The number of matching users with the administrator role.</param>
/// <param name="Page">The zero-based index of the page returned.</param>
/// <param name="PageSize">The maximum number of users on each page.</param>
public sealed record UserManagementPageResponse(
    IReadOnlyList<UserManagementResponse> Items,
    int TotalCount,
    int UserCount,
    int AdministratorCount,
    int Page,
    int PageSize);
