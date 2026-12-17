using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;

namespace DefaulterDetectionSystem.Services;

public sealed class InvitationResendService(IInvitationRepository repository, NotificationMailer mailer)
{
    public bool CanSend => mailer.IsConfigured;

    public async Task<string> ResendAsync(Actor actor, Guid id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (actor.UserId == Guid.Empty || actor.Role is not (ProjectRoles.PlatformAdmin or ProjectRoles.SupportAgent))
            throw new UnauthorizedAccessException("Only platform administrators or support agents can resend invitations.");
        if (id == Guid.Empty) throw new ArgumentException("Invitation ID is required.");
        var token = InvitationToken.Create();
        var target = await repository.ReplaceAsync(actor, id, token.Hash, cancellationToken);
        if (target is null) return "unchanged";
        return await mailer.SendAsync(target, token.Value, cancellationToken) ? "sent" : "delivery-failed";
    }
}
