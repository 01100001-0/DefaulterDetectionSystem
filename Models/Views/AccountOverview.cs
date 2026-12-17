namespace DefaulterDetectionSystem.Models;

public sealed class AccountOverview
{
    public Guid UserId { get; set; }
    public Guid? BusinessId { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string RoleName { get; set; } = string.Empty;
    public bool IsActive { get; set; }
}
