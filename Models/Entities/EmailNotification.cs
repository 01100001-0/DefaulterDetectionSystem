namespace DefaulterDetectionSystem.Models;

public sealed class EmailNotification : BaseEntity
{
    public string RecipientEmail { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string DeliveryStatus { get; set; } = string.Empty;
    public DateTime? LastAttemptDate { get; set; }
    public string? FailureMessage { get; set; }
}
