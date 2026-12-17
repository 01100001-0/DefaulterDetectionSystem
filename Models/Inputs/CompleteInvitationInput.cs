using System.ComponentModel.DataAnnotations;
namespace DefaulterDetectionSystem.Models;
public sealed class CompleteInvitationInput
{
    [Required, StringLength(64, MinimumLength = 64)]
    public string Token { get; set; } = string.Empty;
    [Required, StringLength(100)]
    public string DisplayName { get; set; } = string.Empty;
    [Required, StringLength(128, MinimumLength = 8)]
    public string Password { get; set; } = string.Empty;
    [Required, Compare(nameof(Password))]
    public string ConfirmPassword { get; set; } = string.Empty;
}
