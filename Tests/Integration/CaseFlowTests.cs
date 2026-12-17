using DefaulterDetectionSystem.DataAccess;
using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;

namespace DefaulterDetectionSystem.Tests.Integration;

[TestClass]
public sealed class CaseFlowTests
{
    private static CaseService Service => new(new CaseRepository(TestDb.Source), TestDb.Protector, TestDb.Hasher);

    private static CaseSubmission Case(string cnic, string? invoice = null) => new()
    {
        FullName = "Synthetic Person", Cnic = cnic, ProductName = "Phone", ProductCategory = "Electronics",
        InvoiceReference = invoice ?? "INV-" + Guid.NewGuid().ToString("N")[..8], PurchaseDate = new DateTime(2026, 1, 15), OriginalAmount = 1500.50m,
        ContactAttempts = "Called twice", Description = "Balance unpaid after due date."
    };

    private static async Task<(Actor Admin, Actor Employee)> BusinessAsync()
    {
        var admin = await TestDb.CreateBusinessAdminAsync();
        return (admin, await TestDb.CreateBusinessUserAsync(admin.BusinessId!.Value, ProjectRoles.BusinessEmployee));
    }

    [TestMethod]
    public async Task Pending_case_is_private_until_approved_then_searchable_by_other_businesses()
    {
        var (_, employee) = await BusinessAsync();
        var (otherAdmin, _) = await BusinessAsync();
        var verifier = await TestDb.CreateStaffAsync(ProjectRoles.CaseVerifier);
        var cnic = TestDb.RandomCnic();

        var id = await Service.SubmitAsync(employee, Case(cnic), [TestDb.Pdf("invoice.pdf")]);
        Assert.IsTrue((await Service.GetBusinessCasesAsync(employee)).Items.Any(c => c.CaseId == id && c.Status == ReviewStatus.Pending));
        Assert.IsEmpty((await Service.SearchAsync(otherAdmin, cnic)).Cases, "Pending cases never appear in search.");
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => Service.GetDetailAsync(otherAdmin, id));

        Assert.IsTrue(await TestDb.AnyPageAsync(p => Service.GetReviewQueueAsync(verifier, p), c => c.CaseId == id));
        var detail = (await Service.GetDetailAsync(verifier, id))!;
        Assert.AreEqual(CnicRules.Format(cnic), detail.Cnic);
        Assert.IsNotNull(await Service.GetEvidenceAsync(verifier, detail.Evidence.Single().Id));
        Assert.IsNull(await new CaseRepository(TestDb.Source).GetEvidenceAsync(otherAdmin.UserId, detail.Evidence.Single().Id, default)
            .ContinueWith(t => t.IsFaulted ? null : t.Result), "Another business cannot download the evidence.");

        Assert.IsTrue(await Service.ReviewAsync(verifier, id, ReviewStatus.Approved, ""));
        Assert.IsFalse(await Service.ReviewAsync(verifier, id, ReviewStatus.Rejected, "late"), "A decided case cannot be reviewed again.");

        var search = await Service.SearchAsync(otherAdmin, cnic.Insert(5, "-").Insert(13, "-"));
        var hit = search.Cases.Single();
        Assert.AreEqual(id, hit.CaseId);
        Assert.AreEqual(1, hit.EvidenceCount);
        Assert.AreEqual(1500.50m, hit.OriginalAmount);
        Assert.IsTrue(await TestDb.ScalarAsync<long>("SELECT count(*) FROM project_audit_log WHERE action_name = 'CnicSearched' AND performed_by_user_id = $1", otherAdmin.UserId) >= 1);
    }

    [TestMethod]
    public async Task Rejected_case_is_never_searchable()
    {
        var (admin, _) = await BusinessAsync();
        var verifier = await TestDb.CreateStaffAsync(ProjectRoles.CaseVerifier);
        var cnic = TestDb.RandomCnic();
        var id = await Service.SubmitAsync(admin, Case(cnic), []);
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => Service.ReviewAsync(verifier, id, ReviewStatus.Rejected, ""));
        Assert.IsTrue(await Service.ReviewAsync(verifier, id, ReviewStatus.Rejected, "Evidence does not show the debt."));
        Assert.IsEmpty((await Service.SearchAsync(admin, cnic)).Cases);
        Assert.AreEqual("Evidence does not show the debt.", (await Service.GetDetailAsync(admin, id))!.Review!.Reason);
    }

    [TestMethod]
    public async Task Duplicate_invoice_is_rejected_by_service_and_database()
    {
        var (admin, employee) = await BusinessAsync();
        await Service.SubmitAsync(admin, Case(TestDb.RandomCnic(), "INV-DUP"), []);
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => Service.SubmitAsync(employee, Case(TestDb.RandomCnic(), " inv-dup "), []));

        var person = new CasePerson { FullName = "X", EncryptedCnic = "e", CnicLookupHash = "h" };
        var details = new DefaulterCase { Id = Guid.NewGuid(), ProductName = "P", ProductCategory = "C", InvoiceReference = "inv-dup", PurchaseDate = DateTime.Today, ContactAttempts = "c", Description = "d" };
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => new CaseRepository(TestDb.Source).AddPendingAsync(employee.UserId, person, details, [], default));
    }

    [TestMethod]
    public async Task Edit_rules_owner_or_prime_admin_and_only_while_pending()
    {
        var (admin, employee) = await BusinessAsync();
        var colleague = await TestDb.CreateBusinessUserAsync(admin.BusinessId!.Value, ProjectRoles.BusinessEmployee);
        var verifier = await TestDb.CreateStaffAsync(ProjectRoles.CaseVerifier);
        var id = await Service.SubmitAsync(employee, Case(TestDb.RandomCnic()), []);

        var edit = (await Service.GetDetailAsync(employee, id))!.ToSubmission();
        edit.Description = "Corrected description.";
        edit.Cnic = TestDb.RandomCnic();
        Assert.IsTrue(await Service.UpdatePendingAsync(employee, id, edit));
        Assert.IsFalse(await Service.UpdatePendingAsync(colleague, id, edit), "Employees edit only their own cases.");
        Assert.IsTrue(await Service.UpdatePendingAsync(admin, id, edit), "The prime admin may edit any pending case of the business.");
        Assert.AreEqual("Corrected description.", (await Service.GetDetailAsync(admin, id))!.Description);

        await Service.ReviewAsync(verifier, id, ReviewStatus.Approved, "");
        Assert.IsFalse(await Service.UpdatePendingAsync(employee, id, edit), "Approved case facts are read-only.");
        Assert.IsTrue((await Service.SearchAsync(admin, edit.Cnic)).Cases.Any(c => c.CaseId == id), "Search uses the edited CNIC.");
    }

    [TestMethod]
    public async Task Wrong_roles_are_refused()
    {
        var (_, employee) = await BusinessAsync();
        var verifier = await TestDb.CreateStaffAsync(ProjectRoles.CaseVerifier);
        var id = await Service.SubmitAsync(employee, Case(TestDb.RandomCnic()), []);
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => Service.ReviewAsync(employee, id, ReviewStatus.Approved, ""));
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => new CaseRepository(TestDb.Source).ReviewAsync(employee.UserId, id, ReviewStatus.Approved, "", null, default));
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => Service.SearchAsync(verifier, TestDb.RandomCnic()));
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => Service.SubmitAsync(verifier, Case(TestDb.RandomCnic()), []));
    }
}
