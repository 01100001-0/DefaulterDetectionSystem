using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;

namespace DefaulterDetectionSystem.Tests;

[TestClass]
public sealed class RulesTests
{
    [TestMethod]
    [DataRow("35202-1234567-1", "3520212345671")]
    [DataRow("3520212345671", "3520212345671")]
    [DataRow(" 35202 1234567 1 ", "3520212345671")]
    public void Cnic_normalizes_valid_values(string input, string expected)
    {
        Assert.IsTrue(CnicRules.TryNormalize(input, out var normalized));
        Assert.AreEqual(expected, normalized);
    }

    [TestMethod]
    [DataRow(null)] [DataRow("")] [DataRow("123456789012")] [DataRow("35202-1234567-12")] [DataRow("3520A12345671")]
    public void Cnic_rejects_invalid_values(string? input) => Assert.IsFalse(CnicRules.TryNormalize(input, out _));

    [TestMethod]
    [DataRow("owner@example.com", true)] [DataRow(" owner@example.com ", true)]
    [DataRow("not-an-email", false)] [DataRow("", false)] [DataRow("Name <a@b.com>", false)]
    public void Email_validation(string input, bool expected) => Assert.AreEqual(expected, EmailRules.IsValid(input));

    [TestMethod]
    public void Evidence_rules_enforce_type_size_and_count()
    {
        Assert.IsTrue(EvidenceRules.IsAllowed("invoice.PDF", 1024));
        Assert.IsFalse(EvidenceRules.IsAllowed("invoice.exe", 1024));
        Assert.IsFalse(EvidenceRules.IsAllowed("invoice.pdf", EvidenceRules.MaximumBytesPerFile + 1));
        Assert.IsFalse(EvidenceRules.IsAllowed("invoice.pdf", 0));
        Assert.IsTrue(EvidenceRules.IsAllowedCount(3));
        Assert.IsFalse(EvidenceRules.IsAllowedCount(4));
    }

    [TestMethod]
    public void Password_rules()
    {
        PasswordRules.Validate("Secret123!", "Secret123!");
        Assert.ThrowsExactly<ArgumentException>(() => PasswordRules.Validate("short", "short"));
        Assert.ThrowsExactly<ArgumentException>(() => PasswordRules.Validate("Secret123!", "Secret124!"));
    }

    [TestMethod]
    public void Only_a_business_verifier_decides_a_pending_application()
    {
        Assert.IsTrue(WorkflowRules.CanReviewApplication(ProjectRoles.BusinessVerifier, ReviewStatus.Pending, ReviewStatus.Pending));
        Assert.IsFalse(WorkflowRules.CanReviewApplication(ProjectRoles.CaseVerifier, ReviewStatus.Pending, ReviewStatus.Pending));
        Assert.IsFalse(WorkflowRules.CanReviewApplication(ProjectRoles.BusinessVerifier, ReviewStatus.Approved, ReviewStatus.Approved), "Already decided.");
        Assert.IsFalse(WorkflowRules.CanReviewApplication(ProjectRoles.BusinessVerifier, ReviewStatus.Rejected, ReviewStatus.Pending), "Already rejected.");
    }

    [TestMethod]
    public void Employee_can_edit_only_own_pending_case()
    {
        Guid business = Guid.NewGuid(), me = Guid.NewGuid(), other = Guid.NewGuid();
        Assert.IsTrue(WorkflowRules.CanEditCase(ProjectRoles.BusinessEmployee, business, business, me, me, ReviewStatus.Pending));
        Assert.IsFalse(WorkflowRules.CanEditCase(ProjectRoles.BusinessEmployee, business, business, me, other, ReviewStatus.Pending));
        Assert.IsFalse(WorkflowRules.CanEditCase(ProjectRoles.BusinessEmployee, business, business, me, me, ReviewStatus.Approved));
        Assert.IsFalse(WorkflowRules.CanEditCase(ProjectRoles.BusinessPrimeAdmin, business, Guid.NewGuid(), me, other, ReviewStatus.Pending));
        Assert.IsTrue(WorkflowRules.CanEditCase(ProjectRoles.BusinessPrimeAdmin, business, business, me, other, ReviewStatus.Pending));
    }

    [TestMethod]
    public void Invitation_token_stores_only_a_hash()
    {
        var token = InvitationToken.Create();
        Assert.AreEqual(64, token.Value.Length);
        Assert.AreNotEqual(token.Value, token.Hash);
        Assert.AreEqual(token.Hash, InvitationToken.HashValue(token.Value));
    }

}
