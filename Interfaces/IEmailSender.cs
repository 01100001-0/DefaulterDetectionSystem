namespace DefaulterDetectionSystem.Interfaces;

public interface IEmailSender
{
    bool IsConfigured { get; }
    Task SendInvitationAsync(string email, string displayName, string token, DateTimeOffset expiry, CancellationToken cancellationToken);
    Task SendPasswordResetAsync(string email, string displayName, string token, DateTimeOffset expiry, CancellationToken cancellationToken);
}
