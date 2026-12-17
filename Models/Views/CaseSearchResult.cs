namespace DefaulterDetectionSystem.Models;

public sealed class CaseSearchResult
{
    public Guid CaseId { get; set; }
    public Guid BusinessId { get; set; }
    public string PersonName { get; set; } = string.Empty;
    public string ReportingBusiness { get; set; } = string.Empty;
    public string SubmittedBy { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string InvoiceReference { get; set; } = string.Empty;
    public DateTime PurchaseDate { get; set; }
    public decimal OriginalAmount { get; set; }
    public ReviewStatus Status { get; set; }
    public int EvidenceCount { get; set; }
    public SettlementStatus SettlementStatus { get; set; }
    public decimal AmountPaid { get; set; }
    public decimal Outstanding => OriginalAmount - AmountPaid;
}

/// <summary>CNIC search response: the searched CNIC (formatted) and the approved cases found.</summary>
public sealed class CnicSearchResult
{
    public string Cnic { get; set; } = string.Empty;
    public List<CaseSearchResult> Cases { get; set; } = [];
    public const string NoRecordMessage = "No approved defaulter record found in this system.";
}
