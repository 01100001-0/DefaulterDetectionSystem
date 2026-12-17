using DefaulterDetectionSystem.DataAccess;
using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;

namespace DefaulterDetectionSystem.Tests.Integration;

/// <summary>What each role can and cannot reach, checked in the service and again in the database.</summary>
[TestClass]
public sealed class RoleScopeTests
{
    private static readonly PasswordHasher<ProjectUser> Hasher = new();
    private static AdminRepository Admin => new(TestDb.Source);
    private static AdminRecordsService Records => new(Admin);
    private static AccountService Accounts => new(TestDb.Users, Hasher);
    private static DashboardService Dashboards => new(Admin);

    private static async Task<string> SetPasswordAsync(Actor actor, string password)
    {
        await TestDb.ScalarAsync<object>("UPDATE project_users SET password_hash = $1 WHERE id = $2", Hasher.HashPassword(new ProjectUser(), password), actor.UserId);
        return await TestDb.ScalarAsync<string>("SELECT email FROM project_users WHERE id = $1", actor.UserId);
    }

    // ---------- SupportAgent ----------

    [TestMethod]
    public async Task Support_sees_accounts_invitations_and_emails_only()
    {
        var support = await TestDb.CreateStaffAsync(ProjectRoles.SupportAgent);
        foreach (var kind in AdminRecordsService.SupportKinds)
            Assert.IsNotNull(await Records.GetPageAsync(support, kind, null, null, 1), kind);
        foreach (var kind in new[] { "staff", "applications", "businesses", "cases", "audit" })
        {
            await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => Records.GetPageAsync(support, kind, null, null, 1), kind);
            await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => Admin.GetPageAsync(support.UserId, kind, "", "", 1, default), "database: " + kind);
        }
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => Records.RevokeInvitationAsync(support, Guid.NewGuid()));
    }

    [TestMethod]
    public async Task Support_cannot_change_account_access()
    {
        var support = await TestDb.CreateStaffAsync(ProjectRoles.SupportAgent);
        var verifier = await TestDb.CreateStaffAsync(ProjectRoles.CaseVerifier);
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => new AccountManagementService(TestDb.Users, Admin).SetActiveAsync(support, verifier.UserId, false));
        Assert.IsFalse(await TestDb.Users.UpdateActiveStatusAsync(support, verifier.UserId, false, default), "The database refuses it too.");
    }

    [TestMethod]
    public async Task Support_summary_is_for_support_and_admin_only()
    {
        Assert.IsNotNull(await Dashboards.GetSupportSummaryAsync(await TestDb.CreateStaffAsync(ProjectRoles.SupportAgent)));
        var business = await TestDb.CreateBusinessAdminAsync();
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => Dashboards.GetSupportSummaryAsync(business));
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => Admin.GetSupportSummaryAsync(business.UserId, default));
    }

    // ---------- PlatformAdmin ----------

    [TestMethod]
    public async Task Admin_resets_staff_password_but_not_own_or_business_accounts()
    {
        var admin = await TestDb.CreateStaffAsync(ProjectRoles.PlatformAdmin);
        var verifier = await TestDb.CreateStaffAsync(ProjectRoles.CaseVerifier);
        var email = await SetPasswordAsync(verifier, "OldSecret1!");
        var staff = new StaffAccountService(TestDb.Users, Hasher);

        Assert.IsTrue(await staff.ResetPasswordAsync(admin, verifier.UserId, "NewSecret1!", "NewSecret1!"));
        Assert.IsNull(await Accounts.LoginAsync(new LoginInput { Email = email, Password = "OldSecret1!" }));
        Assert.IsNotNull(await Accounts.LoginAsync(new LoginInput { Email = email, Password = "NewSecret1!" }));

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => staff.ResetPasswordAsync(admin, admin.UserId, "NewSecret1!", "NewSecret1!"));
        var businessUser = await TestDb.CreateBusinessAdminAsync();
        Assert.IsFalse(await staff.ResetPasswordAsync(admin, businessUser.UserId, "NewSecret1!", "NewSecret1!"), "Business users are not staff.");
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => staff.ResetPasswordAsync(verifier, admin.UserId, "NewSecret1!", "NewSecret1!"));
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => TestDb.Users.ResetStaffPasswordAsync(verifier.UserId, admin.UserId, "hash", default));
    }

    [TestMethod]
    public async Task Suspending_a_business_blocks_its_users_until_reactivated()
    {
        var admin = await TestDb.CreateStaffAsync(ProjectRoles.PlatformAdmin);
        var prime = await TestDb.CreateBusinessAdminAsync();
        var email = await SetPasswordAsync(prime, "Secret123!");
        var management = new AccountManagementService(TestDb.Users, Admin);

        Assert.IsTrue(await management.SetBusinessActiveAsync(admin, prime.BusinessId!.Value, false));
        Assert.IsNull(await Accounts.LoginAsync(new LoginInput { Email = email, Password = "Secret123!" }));
        Assert.IsFalse((await TestDb.Users.FindByIdAsync(prime.UserId, default))!.IsActive, "Existing sessions end on the next request.");
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() =>
            new BusinessProfileService(TestDb.Users).GetAsync(prime));

        Assert.IsTrue(await management.SetBusinessActiveAsync(admin, prime.BusinessId.Value, true));
        Assert.IsNotNull(await Accounts.LoginAsync(new LoginInput { Email = email, Password = "Secret123!" }));
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => management.SetBusinessActiveAsync(prime, prime.BusinessId.Value, false));
    }

    // ---------- Verifiers ----------

    [TestMethod]
    public async Task Business_verifier_sees_full_cnic_and_dashboard_counts_the_decision()
    {
        var email = new FakeEmailSender();
        var reviews = new ApplicationReviewService(TestDb.Applications, TestDb.Protector, new NotificationMailer(email, TestDb.Invitations, NullLogger<NotificationMailer>.Instance));
        var bv = await TestDb.CreateStaffAsync(ProjectRoles.BusinessVerifier);
        var id = await new BusinessApplicationService(TestDb.Applications, TestDb.Protector, TestDb.Hasher).SubmitAsync(TestDb.Application("35202-1234567-1"), [TestDb.Pdf()]);

        var before = await Dashboards.GetReviewerSummaryAsync(bv);
        Assert.AreEqual("35202-1234567-1", (await reviews.GetDetailAsync(bv, id))!.RepresentativeCnic, "Verifying the representative needs the real CNIC.");
        await reviews.ReviewAsync(bv, id, ReviewStatus.Approved, "");
        var after = await Dashboards.GetReviewerSummaryAsync(bv);
        Assert.AreEqual(before.Approved + 1, after.Approved);
        Assert.AreEqual(before.Pending - 1, after.Pending);
        Assert.AreEqual(id, after.Recent[0].Id);
        var caseVerifier = await TestDb.CreateStaffAsync(ProjectRoles.CaseVerifier);
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => reviews.GetDetailAsync(caseVerifier, id));
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => TestDb.Applications.GetDetailAsync(caseVerifier.UserId, id, default));
    }

    [TestMethod]
    public async Task Reviewer_summary_is_only_for_verifiers()
    {
        Assert.IsNotNull(await Dashboards.GetReviewerSummaryAsync(await TestDb.CreateStaffAsync(ProjectRoles.CaseVerifier)));
        var admin = await TestDb.CreateStaffAsync(ProjectRoles.PlatformAdmin);
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => Dashboards.GetReviewerSummaryAsync(admin));
        var support = await TestDb.CreateStaffAsync(ProjectRoles.SupportAgent);
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => Admin.GetReviewerSummaryAsync(support.UserId, default));
    }

    // ---------- Business roles ----------

    [TestMethod]
    public async Task Both_business_roles_view_the_profile_only_the_prime_admin_edits_it()
    {
        var prime = await TestDb.CreateBusinessAdminAsync();
        var employee = await TestDb.CreateBusinessUserAsync(prime.BusinessId!.Value, ProjectRoles.BusinessEmployee);
        var profiles = new BusinessProfileService(TestDb.Users);
        var input = new BusinessProfileInput { Email = "new@example.test", Phone = "0300-9999999", Address = "5 New Road", City = "Karachi" };

        Assert.AreEqual(prime.BusinessId, (await profiles.GetAsync(employee))!.Id);
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => profiles.UpdateAsync(employee, input));
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => TestDb.Users.UpdateBusinessProfileAsync(employee.UserId, input, default));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => profiles.UpdateAsync(prime, new BusinessProfileInput { Email = "bad" }));

        Assert.IsTrue(await profiles.UpdateAsync(prime, input));
        var saved = (await profiles.GetAsync(prime))!;
        Assert.AreEqual("Karachi", saved.City);
        Assert.AreEqual("Test Biz", saved.BusinessName, "Verified name cannot change.");
        var platformAdmin = await TestDb.CreateStaffAsync(ProjectRoles.PlatformAdmin);
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => profiles.GetAsync(platformAdmin));
    }
}
