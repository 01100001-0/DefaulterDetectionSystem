namespace DefaulterDetectionSystem.Models;

public sealed class CaseSubmission
{
    public string FullName { get; set; } = string.Empty;
    public string Cnic { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string? CompleteAddress { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string ProductCategory { get; set; } = string.Empty;
    public string InvoiceReference { get; set; } = string.Empty;
    public DateTime? PurchaseDate { get; set; }
    public decimal? OriginalAmount { get; set; }
    public string ContactAttempts { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
}
