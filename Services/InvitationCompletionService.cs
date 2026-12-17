using Microsoft.AspNetCore.Identity;
using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Interfaces;
namespace DefaulterDetectionSystem.Services;

public sealed class InvitationCompletionService(IInvitationRepository repository, IPasswordHasher<ProjectUser> passwordHasher, TimeProvider timeProvider)
{
    public Task<bool> CompleteAsync(string token, string displayName, string password, string confirmPassword, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        TextRules.Require(displayName, "Display name", FieldLimits.PersonName);
        PasswordRules.Validate(password, confirmPassword);
        var account = new ProjectUser { DisplayName = displayName.Trim() };
        var passwordHash = passwordHasher.HashPassword(account, password);
        return repository.CompleteAsync(InvitationToken.HashValue(token), timeProvider.GetUtcNow(), account.DisplayName, passwordHash, cancellationToken);
    }
}
