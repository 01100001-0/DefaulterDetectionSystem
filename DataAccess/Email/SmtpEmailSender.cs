using System.Net;
using System.Net.Mail;
using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;

namespace DefaulterDetectionSystem.DataAccess;

/// <summary>Sends through SMTP, or writes .eml files to PickupDirectory when no SMTP host is set (development).</summary>
public sealed class SmtpEmailSender(EmailSettings settings) : IEmailSender
{
    private bool UsesPickup => string.IsNullOrWhiteSpace(settings.Host) && !string.IsNullOrWhiteSpace(settings.PickupDirectory);

    public bool IsConfigured =>
        (UsesPickup || !string.IsNullOrWhiteSpace(settings.Host)) && !string.IsNullOrWhiteSpace(From) &&
        Uri.TryCreate(settings.PublicBaseUrl, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http";

    private string From => string.IsNullOrWhiteSpace(settings.From) && UsesPickup ? "no-reply@localhost" : settings.From;

    public Task SendInvitationAsync(string email, string displayName, string token, DateTimeOffset expiry, CancellationToken cancellationToken) =>
        SendAsync(email, "Your Defaulter Detection workspace invitation",
            $"Hello {displayName},\n\nComplete your account using this invitation:\n{Link("/account/complete-invitation", token)}\n\n" +
            $"This link expires at {expiry.UtcDateTime:yyyy-MM-dd HH:mm} UTC. Any earlier invitation link for this account no longer works.", cancellationToken);

    public Task SendPasswordResetAsync(string email, string displayName, string token, DateTimeOffset expiry, CancellationToken cancellationToken) =>
        SendAsync(email, "Reset your Defaulter Detection password",
            $"Hello {displayName},\n\nSomeone asked to reset the password for this account. To choose a new password, open:\n{Link("/account/reset-password", token)}\n\n" +
            $"This link works once and expires at {expiry.UtcDateTime:yyyy-MM-dd HH:mm} UTC. If you did not ask for this, ignore this email; your password stays the same.", cancellationToken);

    private string Link(string path, string token) => new Uri(new Uri(settings.PublicBaseUrl), path + "?token=" + Uri.EscapeDataString(token)).AbsoluteUri;

    private async Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken)
    {
        if (!IsConfigured) throw new InvalidOperationException("Email delivery is not configured.");
        using var message = new MailMessage(From, to) { Subject = subject, Body = body, IsBodyHtml = false };
        using var client = CreateClient();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        await client.SendMailAsync(message, timeout.Token);
    }

    private SmtpClient CreateClient()
    {
        if (UsesPickup)
        {
            var folder = Path.GetFullPath(settings.PickupDirectory);
            Directory.CreateDirectory(folder);
            return new SmtpClient { DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory, PickupDirectoryLocation = folder };
        }
        var client = new SmtpClient(settings.Host, settings.Port) { EnableSsl = settings.EnableSsl, UseDefaultCredentials = false };
        if (!string.IsNullOrWhiteSpace(settings.Username)) client.Credentials = new NetworkCredential(settings.Username, settings.Password);
        return client;
    }
}
