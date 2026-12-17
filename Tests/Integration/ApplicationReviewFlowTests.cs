using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;

namespace DefaulterDetectionSystem.Tests.Integration;

[TestClass]
public sealed class ApplicationReviewFlowTests
{
    private static (ApplicationReviewService Service, FakeEmailSender Email) CreateService(bool emailWorks = true)
    {
        var email = new FakeEmailSender(emailWorks);
        var mailer = new NotificationMailer(email, TestDb.Invitations, NullLogger<NotificationMailer>.Instance);
        return (new ApplicationReviewService(TestDb.Applications, TestDb.Protector, mailer), email);
    }

    private static async Task<(Guid Id, string Email)> SubmitAsync()
    {
        var input = TestDb.Application("35202-1234567-1");
        var id = await new BusinessApplicationService(TestDb.Applications, TestDb.Protector, TestDb.Hasher).SubmitAsync(input, [TestDb.Pdf()]);
        return (id, input.RepresentativeEmail);
    }

    [TestMethod]
    public async Task One_approval_creates_business_and_prime_admin_invitation_that_can_be_completed()
    {
        var (service, email) = CreateService();
        var verifier = await TestDb.CreateStaffAsync(ProjectRoles.BusinessVerifier);
        var (id, repEmail) = await SubmitAsync();

        Assert.IsTrue(await TestDb.AnyPageAsync(p => service.GetQueueAsync(verifier, p), a => a.Id == id));
        var detail = (await service.GetDetailAsync(verifier, id))!;
        Assert.AreEqual("35202-1234567-1", detail.RepresentativeCnic);
        Assert.HasCount(1, detail.Documents);
        Assert.IsNotNull(await service.GetDocumentAsync(verifier, detail.Documents[0].Id));

        Assert.AreEqual(ReviewOutcome.InvitationSent, await service.ReviewAsync(verifier, id, ReviewStatus.Approved, ""));
        Assert.AreEqual(ReviewOutcome.Unchanged, await service.ReviewAsync(verifier, id, ReviewStatus.Approved, ""), "Decided once only.");
        Assert.IsFalse(await TestDb.AnyPageAsync(p => service.GetQueueAsync(verifier, p), a => a.Id == id));
        Assert.AreEqual(1L, await TestDb.ScalarAsync<long>("SELECT count(*) FROM businesses WHERE application_id = $1", id));
        Assert.AreEqual(2L, await TestDb.ScalarAsync<long>("SELECT count(*) FROM business_application_reviews WHERE application_id = $1 AND decision = 'Approved'", id));
        Assert.AreEqual("Sent", await TestDb.ScalarAsync<string>(
            "SELECT n.delivery_status FROM email_notifications n JOIN project_invitations i ON i.id = n.invitation_id JOIN businesses b ON b.id = i.business_id WHERE b.application_id = $1", id));
        var (sentTo, token) = email.Sent.Single();
        Assert.AreEqual(repEmail, sentTo);

        var completion = new InvitationCompletionService(TestDb.Invitations, new PasswordHasher<ProjectUser>(), TimeProvider.System);
        Assert.IsTrue(await completion.CompleteAsync(token, "Prime Admin", "Secret123!", "Secret123!"));
        Assert.IsFalse(await completion.CompleteAsync(token, "Again", "Secret123!", "Secret123!"), "A used invitation cannot create a second account.");
        var user = await TestDb.Users.FindByEmailAsync(repEmail, default);
        Assert.AreEqual(ProjectRoles.BusinessPrimeAdmin, user!.RoleName);
        Assert.IsNotNull(user.BusinessId);
    }

    [TestMethod]
    public async Task Wrong_role_cannot_review_and_rejection_needs_reason()
    {
        var (service, email) = CreateService();
        var caseVerifier = await TestDb.CreateStaffAsync(ProjectRoles.CaseVerifier);
        var verifier = await TestDb.CreateStaffAsync(ProjectRoles.BusinessVerifier);
        var admin = await TestDb.CreateStaffAsync(ProjectRoles.PlatformAdmin);
        var (id, _) = await SubmitAsync();

        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => service.ReviewAsync(caseVerifier, id, ReviewStatus.Approved, ""));
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => service.ReviewAsync(admin, id, ReviewStatus.Approved, ""), "Admins view, verifiers decide.");
        // Even if a caller skips the service check, the database refuses the wrong role.
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => TestDb.Applications.ReviewAsync(caseVerifier.UserId, id, ReviewStatus.Approved, "", "", default));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => service.ReviewAsync(verifier, id, ReviewStatus.Rejected, " "));
        Assert.AreEqual(ReviewOutcome.Reviewed, await service.ReviewAsync(verifier, id, ReviewStatus.Rejected, "Registration number not found."));
        Assert.AreEqual("Rejected", await TestDb.ScalarAsync<string>("SELECT representative_review_status FROM business_applications WHERE id = $1", id));
        Assert.AreEqual(0L, await TestDb.ScalarAsync<long>("SELECT count(*) FROM businesses WHERE application_id = $1", id));
        Assert.IsEmpty(email.Sent);
    }

    [TestMethod]
    public async Task Failed_email_is_recorded_as_failed()
    {
        var (service, _) = CreateService(emailWorks: false);
        var verifier = await TestDb.CreateStaffAsync(ProjectRoles.BusinessVerifier);
        var (id, _) = await SubmitAsync();
        Assert.AreEqual(ReviewOutcome.InvitationEmailFailed, await service.ReviewAsync(verifier, id, ReviewStatus.Approved, ""));
        Assert.AreEqual("Failed", await TestDb.ScalarAsync<string>(
            "SELECT n.delivery_status FROM email_notifications n JOIN project_invitations i ON i.id = n.invitation_id JOIN businesses b ON b.id = i.business_id WHERE b.application_id = $1", id));
    }
}
