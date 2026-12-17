using System.ComponentModel.DataAnnotations;

namespace DefaulterDetectionSystem.Models;

public sealed class ChangePasswordInput
{
    [Required, StringLength(128)]
    public string CurrentPassword { get; set; } = string.Empty;
    [Required, StringLength(128, MinimumLength = 8)]
    public string NewPassword { get; set; } = string.Empty;
    [Required, Compare(nameof(NewPassword))]
    public string ConfirmPassword { get; set; } = string.Empty;
}
