using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;
using Microsoft.Extensions.Logging;

namespace DefaulterDetectionSystem.Services;

/// <summary>Sends account emails (invitations, password resets) and records Sent/Failed on the email-notification row.</summary>
public sealed class NotificationMailer(IEmailSender sender, IInvitationRepository invitations, ILogger<NotificationMailer> logger)
{
    public bool IsConfigured => sender.IsConfigured;

    public Task<bool> SendAsync(InvitationDeliveryTarget target, string rawToken, CancellationToken cancellationToken) =>
        DeliverAsync(target, () => sender.SendInvitationAsync(target.Email, target.DisplayName, rawToken, target.ExpiryDate, cancellationToken), cancellationToken);

    public Task<bool> SendPasswordResetAsync(InvitationDeliveryTarget target, string rawToken, CancellationToken cancellationToken) =>
        DeliverAsync(target, () => sender.SendPasswordResetAsync(target.Email, target.DisplayName, rawToken, target.ExpiryDate, cancellationToken), cancellationToken);

    private async Task<bool> DeliverAsync(InvitationDeliveryTarget target, Func<Task> send, CancellationToken cancellationToken)
    {
        var sent = false;
        try
        {
            await send();
            sent = true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) { logger.LogWarning(ex, "Email for notification {Id} failed.", target.NotificationId); }
        await invitations.RecordDeliveryAsync(target.NotificationId, sent, cancellationToken);
        return sent;
    }
}
