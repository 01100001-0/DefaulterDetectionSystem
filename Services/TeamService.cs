using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;

namespace DefaulterDetectionSystem.Services;

/// <summary>BusinessPrimeAdmin's team: view members and invitations, invite, revoke, activate/deactivate employees.</summary>
public sealed class TeamService(IUserRepository users, IInvitationRepository invitations, NotificationMailer mailer)
{
    public bool CanSendEmail => mailer.IsConfigured;

    public Task<TeamView?> GetAsync(Actor actor, CancellationToken cancellationToken = default) =>
        users.GetTeamAsync(RoleGuard.RequireBusinessUser(actor, ProjectRoles.BusinessPrimeAdmin).UserId, actor.BusinessId!.Value, cancellationToken);

    public async Task<InviteOutcome> InviteAsync(Actor actor, EmployeeInvitationInput input, CancellationToken cancellationToken = default)
    {
        RoleGuard.RequireBusinessUser(actor, ProjectRoles.BusinessPrimeAdmin);
        ArgumentNullException.ThrowIfNull(input);
        TextRules.Require(input.DisplayName, "Display name", FieldLimits.PersonName);
        if (!EmailRules.IsValid(input.Email)) throw new ArgumentException("A valid email is required.", nameof(input));

        var token = InvitationToken.Create();
        var result = await invitations.CreateEmployeeInvitationAsync(actor.UserId, input.Email.Trim(), input.DisplayName.Trim(), token.Hash, cancellationToken);
        return result.Result switch
        {
            "member" => InviteOutcome.AlreadyMember,
            "pending" => InviteOutcome.AlreadyInvited,
            _ => await mailer.SendAsync(result.Invitation!, token.Value, cancellationToken) ? InviteOutcome.Sent : InviteOutcome.EmailFailed
        };
    }

    public Task<bool> RevokeAsync(Actor actor, Guid invitationId, CancellationToken cancellationToken = default) =>
        invitations.RevokeEmployeeInvitationAsync(RoleGuard.RequireBusinessUser(actor, ProjectRoles.BusinessPrimeAdmin).UserId, invitationId, cancellationToken);

    /// <summary>The database also re-checks that the target is an employee of the same business.</summary>
    public Task<bool> SetEmployeeActiveAsync(Actor actor, Guid employeeId, bool isActive, CancellationToken cancellationToken = default)
    {
        RoleGuard.RequireBusinessUser(actor, ProjectRoles.BusinessPrimeAdmin);
        if (employeeId == Guid.Empty || employeeId == actor.UserId) throw new ArgumentException("Choose an employee.", nameof(employeeId));
        return users.UpdateActiveStatusAsync(actor, employeeId, isActive, cancellationToken);
    }
}
