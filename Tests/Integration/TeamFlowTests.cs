using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;

namespace DefaulterDetectionSystem.Tests.Integration;

[TestClass]
public sealed class TeamFlowTests
{
    private static (TeamService Team, FakeEmailSender Email) Create()
    {
        var email = new FakeEmailSender();
        return (new TeamService(TestDb.Users, TestDb.Invitations, new NotificationMailer(email, TestDb.Invitations, NullLogger<NotificationMailer>.Instance)), email);
    }

    private static EmployeeInvitationInput Input() => new() { DisplayName = "New Employee", Email = $"emp{Guid.NewGuid():N}@example.test" };

    private static InvitationCompletionService Completion => new(TestDb.Invitations, new PasswordHasher<ProjectUser>(), TimeProvider.System);

    [TestMethod]
    public async Task Invite_send_complete_then_employee_appears_in_team()
    {
        var (team, email) = Create();
        var admin = await TestDb.CreateBusinessAdminAsync();
        var input = Input();

        Assert.AreEqual(InviteOutcome.Sent, await team.InviteAsync(admin, input));
        var invitation = (await team.GetAsync(admin))!.Invitations.Single();
        Assert.AreEqual(InvitationStatus.Pending, invitation.Status);
        Assert.AreEqual("Sent", invitation.DeliveryStatus);
        Assert.AreEqual(InviteOutcome.AlreadyInvited, await team.InviteAsync(admin, input), "A live invitation blocks a duplicate.");

        Assert.IsTrue(await Completion.CompleteAsync(email.Sent.Single().Token, "New Employee", "Secret123!", "Secret123!"));
        var view = (await team.GetAsync(admin))!;
        Assert.AreEqual(InvitationStatus.Used, view.Invitations.Single().Status);
        var employee = view.Members.Single(m => m.RoleName == ProjectRoles.BusinessEmployee);
        Assert.AreEqual(admin.BusinessId, employee.BusinessId);
        Assert.AreEqual(InviteOutcome.AlreadyMember, await team.InviteAsync(admin, input));
    }

    [TestMethod]
    public async Task Revoked_invitation_cannot_be_completed()
    {
        var (team, email) = Create();
        var admin = await TestDb.CreateBusinessAdminAsync();
        await team.InviteAsync(admin, Input());
        var id = (await team.GetAsync(admin))!.Invitations.Single().Id;

        Assert.IsTrue(await team.RevokeAsync(admin, id));
        Assert.IsFalse(await team.RevokeAsync(admin, id));
        Assert.IsFalse(await Completion.CompleteAsync(email.Sent.Single().Token, "X", "Secret123!", "Secret123!"));
    }

    [TestMethod]
    public async Task Prime_admin_manages_only_own_employees()
    {
        var (team, _) = Create();
        var admin = await TestDb.CreateBusinessAdminAsync();
        var other = await TestDb.CreateBusinessAdminAsync();
        var employee = await TestDb.CreateBusinessUserAsync(admin.BusinessId!.Value, ProjectRoles.BusinessEmployee);

        Assert.IsFalse(await team.SetEmployeeActiveAsync(other, employee.UserId, false), "Another business cannot deactivate this employee.");
        await team.InviteAsync(admin, Input());
        var invitationId = (await team.GetAsync(admin))!.Invitations.Single().Id;
        Assert.IsFalse(await team.RevokeAsync(other, invitationId), "Another business cannot revoke this invitation.");
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => TestDb.Users.GetTeamAsync(other.UserId, admin.BusinessId.Value, default));

        Assert.IsTrue(await team.SetEmployeeActiveAsync(admin, employee.UserId, false));
        Assert.IsFalse((await team.GetAsync(admin))!.Members.Single(m => m.UserId == employee.UserId).IsActive);
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => team.SetEmployeeActiveAsync(admin, admin.UserId, false));
    }

    [TestMethod]
    public async Task Employee_cannot_invite_even_through_the_repository()
    {
        var (team, _) = Create();
        var admin = await TestDb.CreateBusinessAdminAsync();
        var employee = await TestDb.CreateBusinessUserAsync(admin.BusinessId!.Value, ProjectRoles.BusinessEmployee);
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => team.InviteAsync(employee, Input()));
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() =>
            TestDb.Invitations.CreateEmployeeInvitationAsync(employee.UserId, "x@example.test", "X", InvitationToken.Create().Hash, default));
    }
}
