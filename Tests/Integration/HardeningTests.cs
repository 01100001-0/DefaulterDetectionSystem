using DefaulterDetectionSystem.DataAccess;
using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace DefaulterDetectionSystem.Tests.Integration;

/// <summary>Sessions, paging, concurrent changes and database limits.</summary>
[TestClass]
public sealed class HardeningTests
{
    private static CaseService Cases => new(new CaseRepository(TestDb.Source), TestDb.Protector, TestDb.Hasher);
    private static SessionService Sessions => new(new SessionRepository(TestDb.Source), TimeProvider.System);

    private static CaseSubmission Case(string? invoice = null) => new()
    {
        FullName = "Synthetic Person", Cnic = TestDb.RandomCnic(), ProductName = "Phone", ProductCategory = "Electronics",
        InvoiceReference = invoice ?? "INV-" + Guid.NewGuid().ToString("N")[..10], PurchaseDate = DateTime.Today.AddDays(-30), OriginalAmount = 1000m,
        ContactAttempts = "Called twice", Description = "Balance unpaid."
    };

    [TestMethod]
    public async Task A_copied_session_fails_after_sign_out_and_in_another_browser()
    {
        var user = await TestDb.CreateStaffAsync(ProjectRoles.SupportAgent);
        var session = await Sessions.StartAsync(user.UserId, "Firefox");
        Assert.IsNotNull(await Sessions.FindAccountAsync(session, user.UserId, "Firefox"));
        Assert.IsNull(await Sessions.FindAccountAsync(session, user.UserId, "Attacker"), "Another browser.");
        Assert.IsNull(await Sessions.FindAccountAsync(session, Guid.NewGuid(), "Firefox"), "Another user's id.");
        await Sessions.EndAsync(session);
        Assert.IsNull(await Sessions.FindAccountAsync(session, user.UserId, "Firefox"), "Signed out.");

        var old = await Sessions.StartAsync(user.UserId, "Firefox");
        await TestDb.ScalarAsync<object>("UPDATE user_sessions SET expires_at = now() - interval '1 second' WHERE id = $1", old);
        Assert.IsNull(await Sessions.FindAccountAsync(old, user.UserId, "Firefox"), "Older than 8 hours.");
    }

    [TestMethod]
    public async Task Lists_load_one_page_and_the_database_counts_the_rest()
    {
        var owner = await TestDb.CreateBusinessAdminAsync();
        for (var i = 0; i < 27; i++) await Cases.SubmitAsync(owner, Case(), []);
        var first = await Cases.GetBusinessCasesAsync(owner);
        var second = await Cases.GetBusinessCasesAsync(owner, null, 2);
        Assert.HasCount(25, first.Items);
        Assert.HasCount(2, second.Items);
        Assert.AreEqual(27, first.Total);
        Assert.AreEqual(2, first.PageCount);
        Assert.IsEmpty(first.Items.Select(c => c.CaseId).Intersect(second.Items.Select(c => c.CaseId)), "No row appears twice.");
        Assert.AreEqual(0, (await Cases.GetBusinessCasesAsync(owner, ReviewStatus.Approved)).Total);
        var stats = await Cases.GetBusinessStatsAsync(owner);
        Assert.AreEqual(27, stats.Pending);
        Assert.AreEqual(27, stats.Months.Sum(m => m.Count));
    }

    [TestMethod]
    public async Task An_outdated_page_cannot_overwrite_or_approve_a_changed_case()
    {
        var owner = await TestDb.CreateBusinessAdminAsync();
        var verifier = await TestDb.CreateStaffAsync(ProjectRoles.CaseVerifier);
        var id = await Cases.SubmitAsync(owner, Case(), []);
        var opened = (await Cases.GetDetailAsync(verifier, id))!;

        var edit = opened.ToSubmission();
        edit.OriginalAmount = 999_999m;
        Assert.IsTrue(await Cases.UpdatePendingAsync(owner, id, edit, [], [], opened.Version));
        Assert.IsFalse(await Cases.UpdatePendingAsync(owner, id, edit, [], [], opened.Version), "Second save from the same old page.");
        Assert.IsFalse(await Cases.ReviewAsync(verifier, id, ReviewStatus.Approved, "", opened.Version), "The verifier read the old amount.");

        var fresh = (await Cases.GetDetailAsync(verifier, id))!;
        Assert.IsTrue(await Cases.ReviewAsync(verifier, id, ReviewStatus.Approved, "", fresh.Version));
    }

    [TestMethod]
    public async Task Twenty_parallel_saves_of_one_invoice_create_exactly_one_case()
    {
        var owner = await TestDb.CreateBusinessAdminAsync();
        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(async _ =>
        {
            try { await Cases.SubmitAsync(owner, Case("INV-RACE"), []); return true; }
            catch (ArgumentException) { return false; }
        }));
        Assert.AreEqual(1, results.Count(saved => saved));
        Assert.AreEqual(1, (await Cases.GetBusinessCasesAsync(owner)).Total);
    }

    [TestMethod]
    public async Task A_failed_save_leaves_nothing_behind()
    {
        var owner = await TestDb.CreateBusinessAdminAsync();
        var marker = "Rollback " + Guid.NewGuid().ToString("N");
        var person = new CasePerson { FullName = marker, EncryptedCnic = "e", CnicLookupHash = "h" };
        var tooLong = new DefaulterCase { Id = Guid.NewGuid(), ProductName = new string('x', 200), ProductCategory = "C", InvoiceReference = marker, PurchaseDate = DateTime.Today, ContactAttempts = "c", Description = "d" };
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => new CaseRepository(TestDb.Source).AddPendingAsync(owner.UserId, person, tooLong, [], default));
        Assert.AreEqual(0L, await TestDb.ScalarAsync<long>("SELECT count(*) FROM case_people WHERE full_name = $1", marker));
    }

    [TestMethod]
    public async Task One_registration_number_has_one_open_application()
    {
        var service = new BusinessApplicationService(TestDb.Applications, TestDb.Protector, TestDb.Hasher);
        var input = TestDb.Application();
        await service.SubmitAsync(input, [TestDb.Pdf()]);
        input.RegistrationNumber = " " + input.RegistrationNumber.ToLowerInvariant() + " ";
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => service.SubmitAsync(input, [TestDb.Pdf()]));
    }

    [TestMethod]
    public async Task Strange_settlement_amounts_are_refused_not_server_errors()
    {
        var owner = await TestDb.CreateBusinessAdminAsync();
        var verifier = await TestDb.CreateStaffAsync(ProjectRoles.CaseVerifier);
        var id = await Cases.SubmitAsync(owner, Case(), []);
        await Cases.ReviewAsync(verifier, id, ReviewStatus.Approved, "");
        foreach (var amount in new[] { 0.001m, -5m, 1000m, 99999999999999999999m })
            await Assert.ThrowsExactlyAsync<ArgumentException>(() => Cases.UpdateSettlementAsync(owner, new SettlementInput { CaseId = id, Status = SettlementStatus.PartiallyPaid, AmountPaid = amount }));
        // The database refuses it too, if the service check is ever bypassed.
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => new CaseRepository(TestDb.Source).UpdateSettlementAsync(owner.UserId,
            new SettlementInput { CaseId = id, Status = SettlementStatus.PartiallyPaid, AmountPaid = 0.001m }, default));
    }

    [TestMethod]
    public async Task Old_password_hashes_are_strengthened_at_sign_in_without_ending_sessions()
    {
        var user = await TestDb.CreateStaffAsync(ProjectRoles.SupportAgent);
        var weak = new PasswordHasher<ProjectUser>(Options.Create(new PasswordHasherOptions { IterationCount = 10_000 })).HashPassword(new ProjectUser(), "Lahore-2026");
        await TestDb.ScalarAsync<object>("UPDATE project_users SET password_hash = $1 WHERE id = $2", weak, user.UserId);
        var before = (await TestDb.Users.FindByIdAsync(user.UserId, default))!;

        var accounts = new AccountService(TestDb.Users, new PasswordHasher<ProjectUser>(Options.Create(new PasswordHasherOptions { IterationCount = 50_000 })));
        Assert.IsNotNull(await accounts.LoginAsync(new LoginInput { Email = before.Email, Password = "Lahore-2026" }));
        var after = (await TestDb.Users.FindByIdAsync(user.UserId, default))!;
        Assert.AreNotEqual(weak, after.PasswordHash);
        Assert.AreEqual(before.UpdatedDate, after.UpdatedDate);
        Assert.IsNotNull(await accounts.LoginAsync(new LoginInput { Email = before.Email, Password = "Lahore-2026" }));
        Assert.IsNull(await accounts.LoginAsync(new LoginInput { Email = before.Email, Password = "wrong" }));
        Assert.AreEqual(2L, await TestDb.ScalarAsync<long>("SELECT count(*) FROM project_audit_log WHERE entity_id = $1 AND action_name = 'SignedIn'", user.UserId));
        Assert.AreEqual(1L, await TestDb.ScalarAsync<long>("SELECT count(*) FROM project_audit_log WHERE entity_id = $1 AND action_name = 'SignInFailed'", user.UserId));
    }

    [TestMethod]
    public async Task Startup_check_knows_whether_the_database_matches_this_build()
    {
        Assert.IsTrue((await DatabaseSetup.CheckAsync(TestDb.Source)).SchemaCurrent, "Run --setup-database on the test database first.");
    }
}
