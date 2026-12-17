namespace DefaulterDetectionSystem.Models;

public sealed class CaseReview : BaseEntity
{
    public Guid CaseId { get; set; }
    public ReviewStatus Decision { get; set; }
    public string Reason { get; set; } = string.Empty;
    public Guid ReviewedByUserId { get; set; }
    public DateTime ReviewedDate { get; set; }
}
