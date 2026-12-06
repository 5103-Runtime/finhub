using FinHub.Api.Data;
using FinHub.Api.DTOs.Admin;
using FinHub.Api.Models;
using FinHub.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FinHub.Api.Controllers;

/// <summary>
/// Lets administrators view application users and enable or disable their accounts.
/// </summary>
/// <param name="dbContext">The database context.</param>
/// <param name="authClient">The authentication client.</param>
[ApiController]
[Route("api/admin/users")]
public sealed class UserManagementController(
    FinHubDbContext dbContext,
    SupabaseAuthClient authClient) : AuthenticatedControllerBase(authClient)
{
    /// <summary>
    /// Lists a page of application users.
    /// </summary>
    /// <param name="sortBy">The field to sort by: email, firstName, lastName, preferredName, role, createdAt, or updatedAt.</param>
    /// <param name="sortOrder">The sort direction: asc or desc.</param>
    /// <param name="page">The zero-based page index.</param>
    /// <param name="pageSize">The number of users per page, from 1 to 100.</param>
    /// <param name="search">An optional case-insensitive search across names, email, role, and ID.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The users and paging metadata.</returns>
    [HttpGet]
    public async Task<ActionResult<UserManagementPageResponse>> List(
        [FromQuery] string? sortBy,
        [FromQuery] string? sortOrder,
        [FromQuery] int page = 0,
        [FromQuery] int pageSize = 25,
        [FromQuery] string? search = null,
        CancellationToken cancellationToken = default)
    {
        (Guid? administratorId, ActionResult? failure) =
            await ResolveAdministratorAsync(dbContext, cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        BadRequestObjectResult? sortingError = ValidateSorting(sortBy, sortOrder);
        if (sortingError is not null)
        {
            return sortingError;
        }

        BadRequestObjectResult? pagingError = ValidatePaging(page, pageSize);
        if (pagingError is not null)
        {
            return pagingError;
        }

        var query = dbContext.Profiles
            .AsNoTracking()
            .Join(
                dbContext.AuthUsers.AsNoTracking(),
                profile => profile.Id,
                authUser => authUser.Id,
                (profile, authUser) => new { Profile = profile, AuthUser = authUser });

        string searchTerm = search?.Trim().ToLowerInvariant() ?? string.Empty;
        var filteredQuery = query;
        if (searchTerm.Length > 0)
        {
            filteredQuery = filteredQuery.Where(user =>
                ((user.Profile.PreferredName ?? user.Profile.FirstName ?? string.Empty)
                    + " "
                    + (user.Profile.LastName ?? string.Empty))
                    .ToLower()
                    .Contains(searchTerm)
                || (user.Profile.FirstName ?? string.Empty).ToLower().Contains(searchTerm)
                || (user.Profile.LastName ?? string.Empty).ToLower().Contains(searchTerm)
                || (user.Profile.PreferredName ?? string.Empty).ToLower().Contains(searchTerm)
                || (user.AuthUser.Email ?? string.Empty).ToLower().Contains(searchTerm)
                || user.Profile.Role.ToLower().Contains(searchTerm)
                || user.Profile.Id.ToString().ToLower().Contains(searchTerm));
        }

        var roleCounts = await filteredQuery
            .GroupBy(user => user.Profile.Role)
            .Select(group => new { Role = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        int totalCount = roleCounts.Sum(roleCount => roleCount.Count);
        int userCount = roleCounts
            .Where(roleCount => roleCount.Role == "user")
            .Select(roleCount => roleCount.Count)
            .SingleOrDefault();
        int administratorCount = roleCounts
            .Where(roleCount => roleCount.Role == "administrator")
            .Select(roleCount => roleCount.Count)
            .SingleOrDefault();
        int lastPage = totalCount == 0 ? 0 : (totalCount - 1) / pageSize;
        int resolvedPage = Math.Min(page, lastPage);

        var orderedQuery = filteredQuery
            .OrderBy(user => user.Profile.CreatedAt)
            .ThenBy(user => user.Profile.Id);

        if (!string.IsNullOrWhiteSpace(sortBy))
        {
            bool descending = string.IsNullOrWhiteSpace(sortOrder)
                || sortOrder.Trim().Equals("desc", StringComparison.OrdinalIgnoreCase);
            string field = sortBy.Trim().ToLowerInvariant();

            orderedQuery = field switch
            {
                "email" => descending
                    ? filteredQuery.OrderByDescending(user => user.AuthUser.Email)
                    : filteredQuery.OrderBy(user => user.AuthUser.Email),
                "firstname" => descending
                    ? filteredQuery.OrderByDescending(user => user.Profile.FirstName)
                    : filteredQuery.OrderBy(user => user.Profile.FirstName),
                "lastname" => descending
                    ? filteredQuery.OrderByDescending(user => user.Profile.LastName)
                    : filteredQuery.OrderBy(user => user.Profile.LastName),
                "preferredname" => descending
                    ? filteredQuery.OrderByDescending(user => user.Profile.PreferredName)
                    : filteredQuery.OrderBy(user => user.Profile.PreferredName),
                "role" => descending
                    ? filteredQuery.OrderByDescending(user => user.Profile.Role)
                    : filteredQuery.OrderBy(user => user.Profile.Role),
                "createdat" => descending
                    ? filteredQuery.OrderByDescending(user => user.Profile.CreatedAt)
                    : filteredQuery.OrderBy(user => user.Profile.CreatedAt),
                "updatedat" => descending
                    ? filteredQuery.OrderByDescending(user => user.Profile.UpdatedAt)
                    : filteredQuery.OrderBy(user => user.Profile.UpdatedAt),
                _ => throw new InvalidOperationException("Validated user sort field was not recognized.")
            };

            orderedQuery = orderedQuery.ThenBy(user => user.Profile.Id);
        }

        List<UserManagementResponse> users = await orderedQuery
            .Skip(resolvedPage * pageSize)
            .Take(pageSize)
            .Select(user => ToResponse(user.Profile, user.AuthUser))
            .ToListAsync(cancellationToken);

        return Ok(new UserManagementPageResponse(
            users,
            totalCount,
            userCount,
            administratorCount,
            resolvedPage,
            pageSize));
    }

    /// <summary>
    /// Validates the requested page and page size.
    /// </summary>
    /// <param name="page">The requested zero-based page index.</param>
    /// <param name="pageSize">The requested number of users per page.</param>
    /// <returns>A bad request result when paging parameters are invalid; otherwise, null.</returns>
    private static BadRequestObjectResult? ValidatePaging(int page, int pageSize)
    {
        if (pageSize < 1 || pageSize > 100)
        {
            return new BadRequestObjectResult(new
            {
                error = "Page size must be between 1 and 100.",
                errorCode = "invalid_page_size"
            });
        }

        if (page < 0 || page > int.MaxValue / pageSize)
        {
            return new BadRequestObjectResult(new
            {
                error = "Page must be a non-negative integer within the supported range.",
                errorCode = "invalid_page"
            });
        }

        return null;
    }

    /// <summary>
    /// Validates the requested sorting field and direction.
    /// </summary>
    /// <param name="sortBy">The requested field to sort by.</param>
    /// <param name="sortOrder">The requested sort direction.</param>
    /// <returns>A bad request result when sorting parameters are invalid; otherwise, null.</returns>
    private static BadRequestObjectResult? ValidateSorting(
        string? sortBy,
        string? sortOrder)
    {
        if (string.IsNullOrWhiteSpace(sortBy))
        {
            return string.IsNullOrWhiteSpace(sortOrder)
                ? null
                : new BadRequestObjectResult(new
                {
                    error = "A sortBy field is required when sortOrder is provided.",
                    errorCode = "missing_sort_field"
                });
        }

        string field = sortBy.Trim().ToLowerInvariant();
        if (field != "email" && field != "firstname" && field != "lastname"
            && field != "preferredname" && field != "role" && field != "createdat" && field != "updatedat")
        {
            return new BadRequestObjectResult(new
            {
                error = "Sort by email, firstName, lastName, preferredName, role, createdAt, or updatedAt.",
                errorCode = "invalid_sort_field"
            });
        }

        string? direction = sortOrder?.Trim();
        if (!string.IsNullOrWhiteSpace(direction)
            && !direction.Equals("asc", StringComparison.OrdinalIgnoreCase)
            && !direction.Equals("desc", StringComparison.OrdinalIgnoreCase))
        {
            return new BadRequestObjectResult(new
            {
                error = "Sort order must be asc or desc.",
                errorCode = "invalid_sort_order"
            });
        }

        return null;
    }

    /// <summary>
    /// Retrieves one application user.
    /// </summary>
    /// <param name="id">The user ID.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The user.</returns>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<UserManagementResponse>> Get(
        Guid id,
        CancellationToken cancellationToken)
    {
        (Guid? administratorId, ActionResult? failure) =
            await ResolveAdministratorAsync(dbContext, cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        UserManagementResponse? user = await dbContext.Profiles
            .AsNoTracking()
            .Join(
                dbContext.AuthUsers.AsNoTracking(),
                profile => profile.Id,
                authUser => authUser.Id,
                (profile, authUser) => new { Profile = profile, AuthUser = authUser })
            .Where(item => item.Profile.Id == id)
            .Select(item => ToResponse(item.Profile, item.AuthUser))
            .SingleOrDefaultAsync(cancellationToken);

        return user is null
            ? NotFound(new
            {
                error = "The user could not be found.",
                errorCode = "user_not_found"
            })
            : Ok(user);
    }

    /// <summary>
    /// Enables or disables one application user's account.
    /// </summary>
    /// <param name="id">The user ID.</param>
    /// <param name="request">The requested account status.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated user.</returns>
    [HttpPatch("{id:guid}")]
    public async Task<ActionResult<UserManagementResponse>> UpdateStatus(
        Guid id,
        [FromBody] UpdateUserStatusRequest request,
        CancellationToken cancellationToken)
    {
        (Guid? administratorId, ActionResult? failure) =
            await ResolveAdministratorAsync(dbContext, cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        bool isEnabled = request.IsEnabled!.Value;
        if (!isEnabled && id == administratorId)
        {
            return BadRequest(new
            {
                error = "Administrators cannot disable their own account.",
                errorCode = "cannot_disable_own_account"
            });
        }

        var user = await dbContext.Profiles
            .Join(
                dbContext.AuthUsers,
                profile => profile.Id,
                authUser => authUser.Id,
                (profile, authUser) => new { Profile = profile, AuthUser = authUser })
            .SingleOrDefaultAsync(item => item.Profile.Id == id, cancellationToken);
        if (user is null)
        {
            return NotFound(new
            {
                error = "The user could not be found.",
                errorCode = "user_not_found"
            });
        }

        // Supabase Auth refuses the user until this time passes.
        user.AuthUser.BannedUntil = isEnabled ? null : DateTime.UtcNow.AddYears(100);
        await dbContext.SaveChangesAsync(cancellationToken);

        return Ok(ToResponse(user.Profile, user.AuthUser));
    }

    /// <summary>
    /// Converts an application profile to an administrator user response.
    /// </summary>
    /// <param name="profile">The profile to convert.</param>
    /// <returns>The user response.</returns>
    private static UserManagementResponse ToResponse(Profile profile, AuthUser authUser) => new(
        profile.Id,
        authUser.Email,
        profile.FirstName,
        profile.LastName,
        profile.PreferredName,
        profile.DateOfBirth,
        profile.Role,
        authUser.BannedUntil is null || authUser.BannedUntil <= DateTime.UtcNow,
        profile.CreatedAt,
        profile.UpdatedAt);
}
