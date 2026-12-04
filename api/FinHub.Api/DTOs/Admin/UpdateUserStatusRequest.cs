using System.ComponentModel.DataAnnotations;

namespace FinHub.Api.DTOs.Admin;

/// <summary>
/// Enables or disables an application user's account.
/// </summary>
public sealed class UpdateUserStatusRequest
{
    /// <summary>
    /// Gets or sets whether the account is enabled.
    /// </summary>
    [Required]
    public bool? IsEnabled { get; set; }
}
