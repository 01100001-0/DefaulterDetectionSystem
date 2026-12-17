using DefaulterDetectionSystem.Interfaces;

namespace DefaulterDetectionSystem.Tests.Integration;

public sealed class FakeEmailSender(bool succeed = true) : IEmailSender
{
    public List<(string Email, string Token)> Sent { get; } = [];
    public bool IsConfigured => true;

    public Task SendInvitationAsync(string email, string displayName, string token, DateTimeOffset expiry, CancellationToken cancellationToken)
    {
        if (!succeed) throw new InvalidOperationException("SMTP down");
        Sent.Add((email, token));
        return Task.CompletedTask;
    }

    public Task SendPasswordResetAsync(string email, string displayName, string token, DateTimeOffset expiry, CancellationToken cancellationToken) =>
        SendInvitationAsync(email, displayName, token, expiry, cancellationToken);
}
