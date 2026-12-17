namespace DefaulterDetectionSystem.Models;

/// <summary>What anyone (no account) sees for a verified record. No business, invoice, evidence or contact details.</summary>
public sealed class PublicRecord
{
    public string PersonName { get; set; } = string.Empty;
    public string ProductCategory { get; set; } = string.Empty;
    public DateTime PurchaseDate { get; set; }
    public decimal OriginalAmount { get; set; }
    public decimal AmountPaid { get; set; }
    public decimal Outstanding => OriginalAmount - AmountPaid;
    public SettlementStatus Status { get; set; }
    public string BusinessCity { get; set; } = string.Empty;
    public DateTime ReportedDate { get; set; }
    public DateTime? SettlementUpdatedDate { get; set; }
}

public sealed class PublicLookupResult
{
    public string Kind { get; set; } = string.Empty;
    public List<PublicRecord> Records { get; set; } = [];
    public int ActiveCount => Records.Count(r => r.Status != SettlementStatus.Cleared);
    public int ClearedCount => Records.Count(r => r.Status == SettlementStatus.Cleared);
    public const string NoRecordMessage = "No verified defaulter record found for this number.";
}

public sealed class SettlementEntry
{
    public SettlementStatus Status { get; set; }
    public decimal AmountPaid { get; set; }
    public string Note { get; set; } = string.Empty;
    public string ChangedBy { get; set; } = string.Empty;
    public DateTime ChangedDate { get; set; }
}
