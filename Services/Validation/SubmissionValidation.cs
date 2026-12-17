using DefaulterDetectionSystem.Models;
namespace DefaulterDetectionSystem.Services;

public static class SubmissionValidation
{
    private static readonly DateTime EarliestPurchase = new(1990, 1, 1);

    public static IReadOnlyList<string> ValidateCase(CaseSubmission submission, bool invoiceAlreadyUsed = false)
    {
        ArgumentNullException.ThrowIfNull(submission);
        return TextRules.Collect(
            TextRules.Check(submission.FullName, "Person name", FieldLimits.PersonName),
            CnicRules.Check(submission.Cnic),
            string.IsNullOrWhiteSpace(submission.PhoneNumber) ? null : PhoneRules.Check(submission.PhoneNumber),
            TextRules.Check(submission.CompleteAddress, "Address", FieldLimits.Address, required: false),
            TextRules.Check(submission.ProductName, "Product name", FieldLimits.Product),
            TextRules.Check(submission.ProductCategory, "Product category", FieldLimits.Category),
            TextRules.Check(submission.InvoiceReference, "Invoice reference", FieldLimits.Invoice)
                ?? (invoiceAlreadyUsed ? "Invoice reference already exists for this business." : null),
            CheckDate(submission.PurchaseDate),
            CheckAmount(submission.OriginalAmount),
            TextRules.Check(submission.ContactAttempts, "Contact attempts", FieldLimits.ContactAttempts),
            TextRules.Check(submission.Description, "Description", FieldLimits.Description));
    }

    // One day of slack: the server clock may be behind the user's time zone.
    private static string? CheckDate(DateTime? date) =>
        date is null ? "Purchase date is required."
        : date > DateTime.UtcNow.Date.AddDays(1) ? "Purchase date cannot be in the future."
        : date < EarliestPurchase ? "Purchase date is too far in the past." : null;

    private static string? CheckAmount(decimal? amount) =>
        amount is null or < 0 ? "Original amount must be zero or greater."
        : amount > FieldLimits.Amount ? $"Original amount can be up to {FieldLimits.Amount:N0}."
        : decimal.Round(amount.Value, 2) != amount ? "Original amount can have at most two decimals." : null;
}
