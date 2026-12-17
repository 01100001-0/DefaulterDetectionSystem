namespace DefaulterDetectionSystem.Models;

/// <summary>One row of the business case list or the CaseVerifier queue.</summary>
public sealed class BusinessCaseSummary
{
    public Guid CaseId { get; set; }
    public Guid BusinessId { get; set; }
    public Guid SubmittedByUserId { get; set; }
    public string SubmittedBy { get; set; } = string.Empty;
    public string BusinessName { get; set; } = string.Empty;
    public string PersonName { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string InvoiceReference { get; set; } = string.Empty;
    public decimal OriginalAmount { get; set; }
    public ReviewStatus Status { get; set; }
    public DateTime CreatedDate { get; set; }
    public SettlementStatus SettlementStatus { get; set; }
    public decimal AmountPaid { get; set; }
}
