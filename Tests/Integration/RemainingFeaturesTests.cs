using DefaulterDetectionSystem.DataAccess;
using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;

namespace DefaulterDetectionSystem.Tests.Integration;

[TestClass]
public sealed class RemainingFeaturesTests
{
    private static readonly PasswordHasher<ProjectUser> Hasher = new();
    private static AccountService Accounts => new(TestDb.Users, Hasher);

    private static (PasswordResetService Service, FakeEmailSender Email) Resets()
    {
        var email = new FakeEmailSender();
        return (new PasswordResetService(TestDb.Users, Hasher, new NotificationMailer(email, TestDb.Invitations, NullLogger<NotificationMailer>.Instance)), email);
    }

    private static async Task<(Actor Actor, string Email)> UserWithPasswordAsync(string password)
    {
        var actor = await TestDb.CreateStaffAsync(ProjectRoles.CaseVerifier);
        await TestDb.ScalarAsync<object>("UPDATE project_users SET password_hash = $1 WHERE id = $2", Hasher.HashPassword(new ProjectUser(), password), actor.UserId);
        return (actor, await TestDb.ScalarAsync<string>("SELECT email FROM project_users WHERE id = $1", actor.UserId));
    }

    // ---------- Forgot password ----------

    [TestMethod]
    public async Task Reset_link_changes_password_once_and_ends_sessions()
    {
        var (resets, email) = Resets();
        var (actor, address) = await UserWithPasswordAsync("OldSecret1!");
        var before = (await TestDb.Users.FindByIdAsync(actor.UserId, default))!.UpdatedDate;

        await resets.RequestAsync(address);
        var token = email.Sent.Single().Token;
        Assert.IsTrue(await resets.CompleteAsync(token, "NewSecret1!", "NewSecret1!"));
        Assert.IsFalse(await resets.CompleteAsync(token, "Other1234!", "Other1234!"), "Single use.");

        Assert.IsNull(await Accounts.LoginAsync(new LoginInput { Email = address, Password = "OldSecret1!" }));
        Assert.IsNotNull(await Accounts.LoginAsync(new LoginInput { Email = address, Password = "NewSecret1!" }));
        Assert.AreNotEqual(before, (await TestDb.Users.FindByIdAsync(actor.UserId, default))!.UpdatedDate, "Other sessions end.");
    }

    [TestMethod]
    public async Task Unknown_email_gets_nothing_and_requests_are_throttled()
    {
        var (resets, email) = Resets();
        await resets.RequestAsync($"nobody{Guid.NewGuid():N}@example.test");
        await resets.RequestAsync("not-an-email");
        Assert.IsEmpty(email.Sent);

        var (_, address) = await UserWithPasswordAsync("OldSecret1!");
        await resets.RequestAsync(address);
        await resets.RequestAsync(address);
        Assert.HasCount(1, email.Sent, "A second request within 2 minutes sends nothing.");
    }

    [TestMethod]
    public async Task Expired_or_replaced_link_does_not_work_and_reset_clears_lockout()
    {
        var (resets, email) = Resets();
        var (actor, address) = await UserWithPasswordAsync("OldSecret1!");
        await resets.RequestAsync(address);
        var first = email.Sent[0].Token;
        await TestDb.ScalarAsync<object>("UPDATE password_resets SET expires_at = now() - interval '1 minute' WHERE user_id = $1", actor.UserId);
        Assert.IsFalse(await resets.CompleteAsync(first, "NewSecret1!", "NewSecret1!"), "Expired.");

        await TestDb.ScalarAsync<object>("UPDATE password_resets SET created_at = now() - interval '5 minutes' WHERE user_id = $1", actor.UserId);
        await TestDb.ScalarAsync<object>("UPDATE project_users SET failed_login_count = 5, lockout_until = now() + interval '15 minutes' WHERE id = $1", actor.UserId);
        await resets.RequestAsync(address);
        Assert.IsTrue(await resets.CompleteAsync(email.Sent[1].Token, "NewSecret1!", "NewSecret1!"));
        Assert.IsNotNull(await Accounts.LoginAsync(new LoginInput { Email = address, Password = "NewSecret1!" }), "Reset also clears the lock.");
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => resets.CompleteAsync(email.Sent[1].Token, "short", "short"));
    }

    // ---------- Evidence on edit ----------

    [TestMethod]
    public async Task Pending_case_evidence_can_be_replaced_up_to_three_files()
    {
        var cases = new CaseService(new CaseRepository(TestDb.Source), TestDb.Protector, TestDb.Hasher);
        var admin = await TestDb.CreateBusinessAdminAsync();
        var submission = new CaseSubmission { FullName = "P", Cnic = TestDb.RandomCnic(), ProductName = "X", ProductCategory = "Y",
            InvoiceReference = "INV-" + Guid.NewGuid().ToString("N")[..8], PurchaseDate = DateTime.Today, OriginalAmount = 10, ContactAttempts = "c", Description = "d" };
        var id = await cases.SubmitAsync(admin, submission, [TestDb.Pdf("a.pdf"), TestDb.Pdf("b.pdf")]);
        var existing = (await cases.GetDetailAsync(admin, id))!;

        Assert.IsTrue(await cases.UpdatePendingAsync(admin, id, existing.ToSubmission(), [existing.Evidence[0].Id], [TestDb.Pdf("c.pdf"), TestDb.Pdf("d.pdf")]));
        CollectionAssert.AreEquivalent(new[] { "b.pdf", "c.pdf", "d.pdf" }, (await cases.GetDetailAsync(admin, id))!.Evidence.Select(e => e.FileName).ToArray());

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => cases.UpdatePendingAsync(admin, id, existing.ToSubmission(), [], [TestDb.Pdf("e.pdf")]),
            "A fourth file is refused by the database.");
        Assert.HasCount(3, (await cases.GetDetailAsync(admin, id))!.Evidence, "Nothing changed after the refusal.");
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => cases.UpdatePendingAsync(admin, id, existing.ToSubmission(), [], [new FileUpload { FileName = "x.exe", Content = [1] }]));

        var verifier = await TestDb.CreateStaffAsync(ProjectRoles.CaseVerifier);
        await cases.ReviewAsync(verifier, id, ReviewStatus.Approved, "");
        Assert.IsFalse(await cases.UpdatePendingAsync(admin, id, existing.ToSubmission(), [], []), "Approved evidence is read-only.");
    }

    // ---------- Unlock ----------

    [TestMethod]
    public async Task Support_unlocks_a_locked_account_business_users_cannot()
    {
        var management = new AccountManagementService(TestDb.Users, new AdminRepository(TestDb.Source));
        var support = await TestDb.CreateStaffAsync(ProjectRoles.SupportAgent);
        var (locked, address) = await UserWithPasswordAsync("RightSecret1!");
        for (var i = 0; i < 5; i++) await Accounts.LoginAsync(new LoginInput { Email = address, Password = "Wrong12345" });
        Assert.IsNull(await Accounts.LoginAsync(new LoginInput { Email = address, Password = "RightSecret1!" }), "Locked.");

        var business = await TestDb.CreateBusinessAdminAsync();
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => management.UnlockAsync(business, locked.UserId));
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => TestDb.Users.UnlockAsync(business.UserId, locked.UserId, default));
        Assert.IsTrue(await management.UnlockAsync(support, locked.UserId));
        Assert.IsFalse(await management.UnlockAsync(support, locked.UserId), "Not locked any more.");
        Assert.IsNotNull(await Accounts.LoginAsync(new LoginInput { Email = address, Password = "RightSecret1!" }));
    }

    [TestMethod]
    public async Task Support_locks_an_account_for_24_hours_but_never_an_administrator_or_itself()
    {
        var management = new AccountManagementService(TestDb.Users, new AdminRepository(TestDb.Source));
        var support = await TestDb.CreateStaffAsync(ProjectRoles.SupportAgent);
        var admin = await TestDb.CreateStaffAsync(ProjectRoles.PlatformAdmin);
        var (user, address) = await UserWithPasswordAsync("RightSecret1!");
        var before = (await TestDb.Users.FindByIdAsync(user.UserId, default))!.UpdatedDate;

        Assert.IsTrue(await management.LockAsync(support, user.UserId));
        Assert.IsFalse(await management.LockAsync(support, user.UserId), "Already locked.");
        Assert.IsNull(await Accounts.LoginAsync(new LoginInput { Email = address, Password = "RightSecret1!" }));
        Assert.AreNotEqual(before, (await TestDb.Users.FindByIdAsync(user.UserId, default))!.UpdatedDate, "Open sessions end.");
        Assert.AreEqual("Locked", (await new AdminRepository(TestDb.Source).GetDetailAsync(support.UserId, "users", user.UserId, default))!.Status);

        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => management.LockAsync(support, admin.UserId));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => management.LockAsync(support, support.UserId));
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => management.LockAsync(user, support.UserId));
        Assert.IsTrue(await management.UnlockAsync(support, user.UserId));
        Assert.IsNotNull(await Accounts.LoginAsync(new LoginInput { Email = address, Password = "RightSecret1!" }));
    }
}
