using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;
using Microsoft.AspNetCore.Identity;
namespace DefaulterDetectionSystem.Services;
public sealed class AdminSetupService(IUserRepository accounts, IPasswordHasher<ProjectUser> hasher)
{
    public Task<bool> CreateAsync(string email, string displayName, string password, CancellationToken cancellationToken = default)
    {
        if (!EmailRules.IsValid(email))
            throw new ArgumentException("Set SetupAdmin:Email to a valid email address.");
        if (string.IsNullOrWhiteSpace(displayName)) throw new ArgumentException("Set SetupAdmin:DisplayName.");
        PasswordRules.Validate(password, password);
        var user = new ProjectUser { Id = Guid.NewGuid(), Email = email.Trim(), DisplayName = displayName.Trim(), RoleName = ProjectRoles.PlatformAdmin, IsActive = true };
        user.PasswordHash = hasher.HashPassword(user, password);
        return accounts.CreateFirstAdminAsync(user, cancellationToken);
    }
}
