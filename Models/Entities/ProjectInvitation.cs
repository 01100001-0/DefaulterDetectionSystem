namespace DefaulterDetectionSystem.Models;

public sealed class ProjectInvitation : BaseEntity
{
    public Guid BusinessId { get; set; }
    public string Email { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string RoleName { get; set; } = string.Empty;
    public string InvitationTokenHash { get; set; } = string.Empty;
    public DateTimeOffset ExpiryDate { get; set; }
    public bool IsUsed { get; set; }
    public bool IsRevoked { get; set; }
}
