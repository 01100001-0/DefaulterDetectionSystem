namespace DefaulterDetectionSystem.Models;

public sealed class InvitationDeliveryTarget
{
    public Guid NotificationId { get; set; }
    public string Email { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public DateTimeOffset ExpiryDate { get; set; }
}
