namespace DefaulterDetectionSystem.Models;

public sealed class BusinessApplicationQueueItem
{
    public Guid Id { get; set; }
    public string BusinessName { get; set; } = string.Empty;
    public string RegistrationNumber { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public ReviewStatus BusinessStatus { get; set; }
    public ReviewStatus RepresentativeStatus { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
