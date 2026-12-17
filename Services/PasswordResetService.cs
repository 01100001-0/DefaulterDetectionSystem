using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;
using Microsoft.AspNetCore.Identity;

namespace DefaulterDetectionSystem.Services;

/// <summary>
/// Self-service password reset. The request never reveals whether an email has an account; the link is random,
/// stored only as a hash, single use and valid for one hour. Completing it ends every existing session.
/// </summary>
public sealed class PasswordResetService(IUserRepository users, IPasswordHasher<ProjectUser> hasher, NotificationMailer mailer)
{
    public bool CanSendEmail => mailer.IsConfigured;

    public async Task RequestAsync(string? email, CancellationToken cancellationToken = default)
    {
        if (!EmailRules.IsValid(email)) return;
        var token = InvitationToken.Create();
        var target = await users.RequestPasswordResetAsync(email!.Trim(), token.Hash, cancellationToken);
        if (target is not null) await mailer.SendPasswordResetAsync(target, token.Value, cancellationToken);
    }

    public Task<bool> CompleteAsync(string? token, string password, string confirmPassword, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token)) throw new ArgumentException("The reset link is incomplete.", nameof(token));
        PasswordRules.Validate(password, confirmPassword);
        return users.CompletePasswordResetAsync(InvitationToken.HashValue(token.Trim()), hasher.HashPassword(new ProjectUser(), password), cancellationToken);
    }
}
