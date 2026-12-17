using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;

namespace DefaulterDetectionSystem.Tests;

[TestClass]
public sealed class ValidationTests
{
    private static BusinessApplicationInput ValidApplication() => new()
    {
        BusinessName = "Synthetic Traders", RegistrationNumber = "REG-1", BusinessEmail = "biz@example.com",
        BusinessPhone = "0300-0000000", BusinessAddress = "1 Test Road", City = "Lahore",
        RepresentativeName = "Test Person", RepresentativeCnic = "35202-1234567-1",
        RepresentativeEmail = "rep@example.com", RepresentativePhone = "0300-1111111"
    };

    private static CaseSubmission ValidCase() => new()
    {
        FullName = "Test Person", Cnic = "3520212345671", ProductName = "Phone", ProductCategory = "Electronics",
        InvoiceReference = "INV-1", PurchaseDate = DateTime.Today, OriginalAmount = 1000m,
        ContactAttempts = "Called twice", Description = "Unpaid balance."
    };

    [TestMethod]
    public void Valid_business_application_has_no_errors() =>
        Assert.IsEmpty(BusinessApplicationService.Validate(ValidApplication()));

    [TestMethod]
    public void Business_application_rejects_bad_cnic_and_email()
    {
        var input = ValidApplication();
        input.RepresentativeCnic = "123";
        input.BusinessEmail = "bad";
        Assert.HasCount(2, BusinessApplicationService.Validate(input));
    }

    [TestMethod]
    public void Valid_case_has_no_errors() => Assert.IsEmpty(SubmissionValidation.ValidateCase(ValidCase()));

    [TestMethod]
    public void Case_rejects_duplicate_invoice_and_negative_amount()
    {
        var input = ValidCase();
        input.OriginalAmount = -1;
        var errors = SubmissionValidation.ValidateCase(input, invoiceAlreadyUsed: true);
        Assert.HasCount(2, errors);
    }

    [TestMethod]
    public void Evidence_validation_rejects_bad_type_count_and_signature()
    {
        Assert.IsEmpty(EvidenceRules.Validate([], required: false));
        Assert.HasCount(1, EvidenceRules.Validate([], required: true));
        Assert.HasCount(1, EvidenceRules.Validate([new() { FileName = "a.exe", Content = [1] }], required: false));
        var pdf = new FileUpload { FileName = "a.pdf", Content = "%PDF-1"u8.ToArray() };
        Assert.HasCount(1, EvidenceRules.Validate([pdf, pdf, pdf, pdf], required: false));
    }

    [TestMethod]
    public void File_signature_must_match_extension()
    {
        Assert.IsTrue(EvidenceRules.HasExpectedSignature(new() { FileName = "a.pdf", Content = "%PDF-1.7"u8.ToArray() }));
        Assert.IsFalse(EvidenceRules.HasExpectedSignature(new() { FileName = "a.png", Content = "%PDF-1.7"u8.ToArray() }));
    }
}
