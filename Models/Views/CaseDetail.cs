namespace DefaulterDetectionSystem.Models;

public sealed class CaseDetail
{
    public Guid Id { get; set; }
    public Guid BusinessId { get; set; }
    public string BusinessName { get; set; } = string.Empty;
    public Guid SubmittedByUserId { get; set; }
    public string SubmittedBy { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string EncryptedCnic { get; set; } = string.Empty;
    /// <summary>Filled by the service after decryption.</summary>
    public string Cnic { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string CompleteAddress { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string ProductCategory { get; set; } = string.Empty;
    public string InvoiceReference { get; set; } = string.Empty;
    public DateTime PurchaseDate { get; set; }
    public decimal OriginalAmount { get; set; }
    public string ContactAttempts { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public ReviewStatus Status { get; set; }
    public DateTime CreatedDate { get; set; }
    /// <summary>Changes on every save; forms send it back so an outdated page cannot overwrite or approve newer facts.</summary>
    public long Version { get; set; }
    public List<DocumentInfo> Evidence { get; set; } = [];
    public ReviewInfo? Review { get; set; }
    public SettlementStatus SettlementStatus { get; set; }
    public decimal AmountPaid { get; set; }
    public decimal Outstanding => OriginalAmount - AmountPaid;
    public List<SettlementEntry> SettlementHistory { get; set; } = [];

    public CaseSubmission ToSubmission() => new()
    {
        FullName = FullName, Cnic = Cnic, PhoneNumber = PhoneNumber, CompleteAddress = CompleteAddress,
        ProductName = ProductName, ProductCategory = ProductCategory, InvoiceReference = InvoiceReference,
        PurchaseDate = PurchaseDate, OriginalAmount = OriginalAmount, ContactAttempts = ContactAttempts, Description = Description
    };
}
