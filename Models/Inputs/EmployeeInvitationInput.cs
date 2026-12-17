using System.ComponentModel.DataAnnotations;

namespace DefaulterDetectionSystem.Models;

public sealed class EmployeeInvitationInput
{
    [Required, StringLength(100)]
    public string DisplayName { get; set; } = string.Empty;
    [Required, EmailAddress, StringLength(EmailRules.MaximumLength)]
    public string Email { get; set; } = string.Empty;
}
