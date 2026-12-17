using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;

namespace DefaulterDetectionSystem.Tests.Integration;

/// <summary>Items from the project guide's testing checklist that other tests do not already cover.</summary>
[TestClass]
public sealed class GuideChecklistTests
{
    private static async Task<(TeamService Team, FakeEmailSender Email, Actor Admin)> InviteAsync(EmployeeInvitationInput input)
    {
        var email = new FakeEmailSender();
        var team = new TeamService(TestDb.Users, TestDb.Invitations, new NotificationMailer(email, TestDb.Invitations, NullLogger<NotificationMailer>.Instance));
        var admin = await TestDb.CreateBusinessAdminAsync();
        await team.InviteAsync(admin, input);
        return (team, email, admin);
    }

    [TestMethod]
    public async Task Expired_invitation_cannot_create_an_account()
    {
        var input = new EmployeeInvitationInput { DisplayName = "Late Joiner", Email = $"late{Guid.NewGuid():N}@example.test" };
        var (_, email, _) = await InviteAsync(input);
        await TestDb.ScalarAsync<object>("UPDATE project_invitations SET expires_at = now() - interval '1 minute' WHERE email = $1", input.Email);

        var completion = new InvitationCompletionService(TestDb.Invitations, new PasswordHasher<ProjectUser>(), TimeProvider.System);
        Assert.IsFalse(await completion.CompleteAsync(email.Sent.Single().Token, "Late Joiner", "Secret123!", "Secret123!"));
        Assert.IsNull(await TestDb.Users.FindByEmailAsync(input.Email, default));
    }

    [TestMethod]
    public async Task Password_is_stored_only_as_a_salted_hash()
    {
        var input = new EmployeeInvitationInput { DisplayName = "Hash Check", Email = $"hash{Guid.NewGuid():N}@example.test" };
        var (_, email, _) = await InviteAsync(input);
        var completion = new InvitationCompletionService(TestDb.Invitations, new PasswordHasher<ProjectUser>(), TimeProvider.System);
        Assert.IsTrue(await completion.CompleteAsync(email.Sent.Single().Token, "Hash Check", "PlainSecret1!", "PlainSecret1!"));

        var stored = await TestDb.ScalarAsync<string>("SELECT password_hash FROM project_users WHERE email = $1", input.Email);
        Assert.DoesNotContain("PlainSecret1!", stored);
        Assert.AreNotEqual(PasswordVerificationResult.Failed, new PasswordHasher<ProjectUser>().VerifyHashedPassword(new ProjectUser(), stored, "PlainSecret1!"));
        var second = new PasswordHasher<ProjectUser>().HashPassword(new ProjectUser(), "PlainSecret1!");
        Assert.AreNotEqual(stored, second, "Salted: the same password never produces the same hash.");
        Assert.AreEqual(0L, await TestDb.ScalarAsync<long>("SELECT count(*) FROM project_invitations WHERE token_hash = $1", email.Sent.Single().Token),
            "Only the token's hash is stored, never the token itself.");
    }
}
