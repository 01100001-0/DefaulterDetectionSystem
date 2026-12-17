using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;
using Microsoft.AspNetCore.Identity;
namespace DefaulterDetectionSystem.Services;
public sealed class AccountService(IUserRepository accounts, IPasswordHasher<ProjectUser> hasher)
{
    // An unknown email is checked against this hash, so it takes as long as a known one and reveals nothing.
    private static readonly ProjectUser Dummy = new();
    private static string? _dummyHash;
    public async Task<ProjectUser?> LoginAsync(LoginInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (string.IsNullOrWhiteSpace(input.Email) || string.IsNullOrEmpty(input.Password) || input.Password.Length > 128) return null;
        var user = await accounts.FindByEmailAsync(input.Email.Trim(), cancellationToken);
        _dummyHash ??= hasher.HashPassword(Dummy, Guid.NewGuid().ToString());
        var check = hasher.VerifyHashedPassword(user ?? Dummy, user?.PasswordHash ?? _dummyHash, input.Password);
        if (user is null) return null;
        var valid = check != PasswordVerificationResult.Failed;
        var accepted = await accounts.RecordLoginAsync(user.Id, user.PasswordHash, valid, cancellationToken);
        if (!accepted || !valid || !user.IsActive) return null;
        if (check == PasswordVerificationResult.SuccessRehashNeeded)
            await accounts.UpgradePasswordHashAsync(user.Id, user.PasswordHash, hasher.HashPassword(user, input.Password), cancellationToken);
        return user;
    }

    /// <summary>Returns the updated account (so the caller can re-issue the sign-in cookie), or null if the current password is wrong.</summary>
    public async Task<ProjectUser?> ChangePasswordAsync(Actor actor, string currentPassword, string newPassword, string confirmPassword, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        PasswordRules.Validate(newPassword, confirmPassword);
        var user = await accounts.FindByIdAsync(actor.UserId, cancellationToken);
        if (user is null || !user.IsActive || string.IsNullOrEmpty(currentPassword) ||
            hasher.VerifyHashedPassword(user, user.PasswordHash, currentPassword) == PasswordVerificationResult.Failed) return null;
        if (!await accounts.ChangePasswordAsync(user.Id, user.PasswordHash, hasher.HashPassword(user, newPassword), cancellationToken)) return null;
        return await accounts.FindByIdAsync(user.Id, cancellationToken);
    }
}
