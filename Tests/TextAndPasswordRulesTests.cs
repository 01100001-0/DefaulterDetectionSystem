using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;

namespace DefaulterDetectionSystem.Tests;

[TestClass]
public sealed class TextAndPasswordRulesTests
{
    [TestMethod]
    [DataRow("<script>alert(1)</script>")] [DataRow("hi <img src=x onerror=alert(1)>")] [DataRow("</td>")] [DataRow("<!-- x -->")] [DataRow("a\0b")] [DataRow("a\u001bb")]
    public void Text_refuses_scripts_and_hidden_characters(string value) => Assert.IsNotNull(TextRules.Check(value, "Field", 100));

    [TestMethod]
    [DataRow("O'Brien & Sons (Pvt) Ltd.")] [DataRow("paid < 5000 and > 100")] [DataRow("line one\nline two")] [DataRow("علی رضا")]
    public void Text_accepts_normal_writing(string value) => Assert.IsNull(TextRules.Check(value, "Field", 100));

    [TestMethod]
    public void Text_enforces_length_and_required()
    {
        Assert.IsNotNull(TextRules.Check(new string('x', 101), "Field", 100));
        Assert.IsNotNull(TextRules.Check("  ", "Field", 100));
        Assert.IsNull(TextRules.Check("  ", "Field", 100, required: false));
    }

    [TestMethod]
    [DataRow("onlyletters!")] [DataRow("12345678!")] [DataRow("NoSpecial123")] [DataRow("Ab1!")] [DataRow("P@ssw0rd!")] [DataRow("Pakistan123!")]
    public void Weak_or_common_passwords_are_refused(string password) =>
        Assert.ThrowsExactly<ArgumentException>(() => PasswordRules.Validate(password, password));

    [TestMethod]
    public void Browser_pattern_agrees_with_the_server_rule()
    {
        foreach (var (password, ok) in new[] { ("Lahore-2026", true), ("Demo@2026!", true), ("NoSpecial123", false), ("onlyletters!", false), ("Ab1!", false) })
            Assert.AreEqual(ok, System.Text.RegularExpressions.Regex.IsMatch(password, "^(?:" + PasswordRules.HtmlPattern + ")$"), password);
    }

    [TestMethod]
    public void Phone_accepts_only_ordinary_digits() => Assert.IsFalse(PhoneRules.TryNormalize("٠٣٠٠١٢٣٤٥٦٧", out _));

    [TestMethod]
    [DataRow(null, 1)] [DataRow("abc", 1)] [DataRow("-5", 1)] [DataRow("0", 1)] [DataRow("99999999999", 1)] [DataRow("7", 7)]
    public void Page_numbers_are_read_safely(string? value, int expected) => Assert.AreEqual(expected, PagedResult<int>.ParsePage(value));

    [TestMethod]
    public void Case_refuses_future_dates_and_impossible_amounts()
    {
        CaseSubmission Case(DateTime date, decimal amount) => new()
        {
            FullName = "Test Person", Cnic = "3520212345671", ProductName = "Phone", ProductCategory = "Electronics", InvoiceReference = "INV-1",
            PurchaseDate = date, OriginalAmount = amount, ContactAttempts = "Called", Description = "Unpaid."
        };
        Assert.IsEmpty(SubmissionValidation.ValidateCase(Case(DateTime.Today, 10.50m)));
        Assert.HasCount(1, SubmissionValidation.ValidateCase(Case(DateTime.Today.AddDays(5), 10m)));
        Assert.HasCount(1, SubmissionValidation.ValidateCase(Case(DateTime.Today, 10.555m)));
        Assert.HasCount(1, SubmissionValidation.ValidateCase(Case(DateTime.Today, 9_999_999_999m)));
    }
}
