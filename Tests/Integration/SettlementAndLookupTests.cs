using DefaulterDetectionSystem.DataAccess;
using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;

namespace DefaulterDetectionSystem.Tests.Integration;

[TestClass]
public sealed class SettlementAndLookupTests
{
    private static CaseRepository Repo => new(TestDb.Source);
    private static CaseService Cases => new(Repo, TestDb.Protector, TestDb.Hasher);
    private static PublicLookupService Lookup => new(Repo, TestDb.Hasher);

    private static CaseSubmission Case(string cnic, string? phone = null, decimal amount = 1000m) => new()
    {
        FullName = "Ali Raza Khan", Cnic = cnic, PhoneNumber = phone, ProductName = "Phone", ProductCategory = "Electronics",
        InvoiceReference = "INV-" + Guid.NewGuid().ToString("N")[..8], PurchaseDate = new DateTime(2026, 3, 10), OriginalAmount = amount,
        ContactAttempts = "Called", Description = "Unpaid."
    };

    private static async Task<(Actor Admin, Actor Employee, Actor Verifier)> SetupAsync()
    {
        var admin = await TestDb.CreateBusinessAdminAsync();
        var employee = await TestDb.CreateBusinessUserAsync(admin.BusinessId!.Value, ProjectRoles.BusinessEmployee);
        return (admin, employee, await TestDb.CreateStaffAsync(ProjectRoles.CaseVerifier));
    }

    private static async Task<Guid> ApprovedCaseAsync(Actor submitter, Actor verifier, string cnic, string? phone = null)
    {
        var id = await Cases.SubmitAsync(submitter, Case(cnic, phone), []);
        await Cases.ReviewAsync(verifier, id, ReviewStatus.Approved, "");
        return id;
    }

    [TestMethod]
    public async Task Business_records_partial_then_full_payment_and_history_is_kept()
    {
        var (admin, employee, verifier) = await SetupAsync();
        var id = await ApprovedCaseAsync(employee, verifier, TestDb.RandomCnic());

        Assert.IsTrue(await Cases.UpdateSettlementAsync(employee, new() { CaseId = id, Status = SettlementStatus.PartiallyPaid, AmountPaid = 400m, Note = "Cash" }));
        Assert.IsFalse(await Cases.UpdateSettlementAsync(employee, new() { CaseId = id, Status = SettlementStatus.PartiallyPaid, AmountPaid = 400m }), "Nothing changed.");
        Assert.IsTrue(await Cases.UpdateSettlementAsync(admin, new() { CaseId = id, Status = SettlementStatus.Cleared, Note = "Receipt 9" }));

        var detail = (await Cases.GetDetailAsync(admin, id))!;
        Assert.AreEqual(SettlementStatus.Cleared, detail.SettlementStatus);
        Assert.AreEqual(1000m, detail.AmountPaid, "Cleared always means fully paid.");
        Assert.HasCount(2, detail.SettlementHistory);
        Assert.AreEqual(SettlementStatus.PartiallyPaid, detail.SettlementHistory[^1].Status);
    }

    [TestMethod]
    public async Task Settlement_rules_scope_and_amounts()
    {
        var (admin, employee, verifier) = await SetupAsync();
        var colleague = await TestDb.CreateBusinessUserAsync(admin.BusinessId!.Value, ProjectRoles.BusinessEmployee);
        var (otherAdmin, _, _) = await SetupAsync();
        var approved = await ApprovedCaseAsync(employee, verifier, TestDb.RandomCnic());
        var pending = await Cases.SubmitAsync(employee, Case(TestDb.RandomCnic()), []);

        var cleared = new SettlementInput { CaseId = approved, Status = SettlementStatus.Cleared };
        Assert.IsFalse(await Cases.UpdateSettlementAsync(colleague, cleared), "Employees update only their own cases.");
        Assert.IsFalse(await Cases.UpdateSettlementAsync(otherAdmin, cleared), "Another business cannot.");
        Assert.IsFalse(await Cases.UpdateSettlementAsync(employee, new() { CaseId = pending, Status = SettlementStatus.Cleared }), "Only approved cases.");
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => Cases.UpdateSettlementAsync(employee, new() { CaseId = approved, Status = SettlementStatus.PartiallyPaid }));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => Cases.UpdateSettlementAsync(employee, new() { CaseId = approved, Status = SettlementStatus.PartiallyPaid, AmountPaid = 1000m }), "Partial must be below the original.");
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => Cases.UpdateSettlementAsync(verifier, cleared));
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => Repo.UpdateSettlementAsync(verifier.UserId, cleared, default), "The database refuses staff too.");
    }

    [TestMethod]
    public async Task Public_lookup_shows_approved_records_masked_including_cleared_ones()
    {
        var (admin, employee, verifier) = await SetupAsync();
        var cnic = TestDb.RandomCnic();
        var cleared = await ApprovedCaseAsync(employee, verifier, cnic);
        await ApprovedCaseAsync(admin, verifier, cnic);
        await Cases.SubmitAsync(admin, Case(cnic), []);                          // pending: never public
        await Cases.UpdateSettlementAsync(employee, new() { CaseId = cleared, Status = SettlementStatus.Cleared });

        var result = await Lookup.LookupAsync("cnic", cnic.Insert(5, "-").Insert(13, "-"));
        Assert.HasCount(2, result.Records);
        Assert.AreEqual(1, result.ClearedCount);
        Assert.AreEqual(1, result.ActiveCount);
        Assert.IsTrue(result.Records.All(r => r.PersonName == "Ali R*** K***"));
        Assert.IsEmpty((await Lookup.LookupAsync("cnic", TestDb.RandomCnic())).Records);
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => Lookup.LookupAsync("cnic", "123"));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => Lookup.LookupAsync("email", "x@y.z"));
    }

    [TestMethod]
    public async Task Phone_lookup_matches_any_format_and_backfill_fills_old_rows()
    {
        var (_, employee, verifier) = await SetupAsync();
        var phone = "0333-" + Random.Shared.Next(1000000, 9999999);
        var id = await ApprovedCaseAsync(employee, verifier, TestDb.RandomCnic(), phone);
        Assert.HasCount(1, (await Lookup.LookupAsync("phone", "+92 " + phone[1..].Replace("-", " "))).Records);

        // Simulate a row saved before phone search existed, then backfill it.
        await TestDb.ScalarAsync<object>("UPDATE case_people SET phone_lookup_hash = NULL WHERE id = (SELECT person_id FROM defaulter_cases WHERE id = $1)", id);
        Assert.IsEmpty((await Lookup.LookupAsync("phone", phone)).Records);
        Assert.IsTrue(await Cases.BackfillPhoneHashesAsync() >= 1);
        Assert.HasCount(1, (await Lookup.LookupAsync("phone", phone)).Records);
        Assert.AreEqual(0L, await TestDb.ScalarAsync<long>("SELECT count(*) FROM project_audit_log WHERE action_name = 'PublicLookup' AND details NOT IN ('cnic','phone')"),
            "Audit stores only the search type, never the number.");
    }
}
