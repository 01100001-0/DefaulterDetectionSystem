using Microsoft.AspNetCore.Identity;
using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Interfaces;
namespace DefaulterDetectionSystem.Services;

public sealed class StaffAccountService(IUserRepository repository, IPasswordHasher<ProjectUser> passwordHasher)
{
    private static readonly string[] StaffRoles =
    [
        ProjectRoles.PlatformAdmin, ProjectRoles.BusinessVerifier, ProjectRoles.CaseVerifier, ProjectRoles.SupportAgent
    ];

    public Task<Guid> CreateAsync(Actor actor, StaffAccountInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(input);
        if (actor.UserId == Guid.Empty || actor.Role != ProjectRoles.PlatformAdmin)
            throw new UnauthorizedAccessException("Only a platform administrator can create staff accounts.");
        TextRules.Require(input.DisplayName, "Display name", FieldLimits.PersonName);
        if (!EmailRules.IsValid(input.Email))
            throw new ArgumentException("A valid email is required.", nameof(input));
        if (!StaffRoles.Contains(input.RoleName, StringComparer.Ordinal)) throw new ArgumentException("Select a valid staff role.", nameof(input));
        PasswordRules.Validate(input.Password, input.ConfirmPassword);
        var user = new ProjectUser { Id = Guid.NewGuid(), DisplayName = input.DisplayName.Trim(), Email = input.Email.Trim(), RoleName = input.RoleName, IsActive = true };
        user.PasswordHash = passwordHasher.HashPassword(user, input.Password);
        return repository.CreateStaffAsync(actor, user, cancellationToken);
    }

    /// <summary>Admin sets a new password for another staff member; they are signed out everywhere.</summary>
    public Task<bool> ResetPasswordAsync(Actor actor, Guid staffId, string password, string confirmPassword, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (actor.UserId == Guid.Empty || actor.Role != ProjectRoles.PlatformAdmin)
            throw new UnauthorizedAccessException("Only a platform administrator can reset staff passwords.");
        if (staffId == Guid.Empty || staffId == actor.UserId) throw new ArgumentException("Use Change password for your own account.", nameof(staffId));
        PasswordRules.Validate(password, confirmPassword);
        return repository.ResetStaffPasswordAsync(actor.UserId, staffId, passwordHasher.HashPassword(new ProjectUser(), password), cancellationToken);
    }
}
