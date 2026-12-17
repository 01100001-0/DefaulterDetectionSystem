namespace DefaulterDetectionSystem.Models;

public sealed class DefaulterCase : BaseEntity
{
    public Guid BusinessId { get; set; }
    public Guid SubmittedByUserId { get; set; }
    public Guid PersonId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string ProductCategory { get; set; } = string.Empty;
    public string InvoiceReference { get; set; } = string.Empty;
    public DateTime PurchaseDate { get; set; }
    public decimal OriginalAmount { get; set; }
    public string ContactAttempts { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public ReviewStatus Status { get; set; } = ReviewStatus.Pending;
    public List<CaseEvidence> Evidence { get; set; } = [];
}
