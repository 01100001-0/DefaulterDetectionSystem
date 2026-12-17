using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Interfaces;
namespace DefaulterDetectionSystem.Services;

public sealed class AccountManagementService(IUserRepository repository, IAdminRepository admin)
{


    public async Task<bool> SetActiveAsync(Actor actor, Guid targetUserId, bool isActive, CancellationToken cancellationToken = default)
    {
        ValidateActor(actor);
        if (targetUserId == Guid.Empty) throw new ArgumentException("User ID is required.", nameof(targetUserId));
        // SupportAgent looks accounts up but cannot change access (least privilege).
        if (actor.Role is not (ProjectRoles.PlatformAdmin or ProjectRoles.BusinessPrimeAdmin))
            throw new UnauthorizedAccessException("You cannot change account status.");
        if (actor.Role == ProjectRoles.BusinessPrimeAdmin && (actor.BusinessId is null || actor.BusinessId == Guid.Empty))
            throw new UnauthorizedAccessException("A business administrator must belong to a business.");

        var target = await repository.FindOverviewByIdAsync(targetUserId, cancellationToken);
        if (target is null) return false;
        if (actor.Role == ProjectRoles.BusinessPrimeAdmin && (target.BusinessId != actor.BusinessId || target.RoleName != ProjectRoles.BusinessEmployee))
            throw new UnauthorizedAccessException("A business administrator can manage only employees in their business.");
        return await repository.UpdateActiveStatusAsync(actor, targetUserId, isActive, cancellationToken);
    }

    /// <summary>Suspending a business signs out its users and blocks sign-in, cases and search until reactivated.</summary>
    public Task<bool> SetBusinessActiveAsync(Actor actor, Guid businessId, bool isActive, CancellationToken cancellationToken = default)
    {
        ValidateActor(actor);
        if (actor.Role != ProjectRoles.PlatformAdmin) throw new UnauthorizedAccessException("Only a platform administrator can suspend a business.");
        if (businessId == Guid.Empty) throw new ArgumentException("Business ID is required.", nameof(businessId));
        return admin.SetBusinessActiveAsync(actor.UserId, businessId, isActive, cancellationToken);
    }

    /// <summary>Blocks sign-in for 24 hours and signs the person out everywhere, for example after a stolen password.</summary>
    public Task<bool> LockAsync(Actor actor, Guid targetUserId, CancellationToken cancellationToken = default)
    {
        RoleGuard.Require(actor, ProjectRoles.PlatformAdmin, ProjectRoles.SupportAgent);
        if (targetUserId == Guid.Empty || targetUserId == actor.UserId) throw new ArgumentException("Choose another person's account.", nameof(targetUserId));
        return repository.LockAsync(actor.UserId, targetUserId, cancellationToken);
    }

    /// <summary>Clears a lock early (wrong passwords: 15 minutes; locked by staff: 24 hours).</summary>
    public Task<bool> UnlockAsync(Actor actor, Guid targetUserId, CancellationToken cancellationToken = default)
    {
        RoleGuard.Require(actor, ProjectRoles.PlatformAdmin, ProjectRoles.SupportAgent);
        if (targetUserId == Guid.Empty) throw new ArgumentException("User ID is required.", nameof(targetUserId));
        return repository.UnlockAsync(actor.UserId, targetUserId, cancellationToken);
    }

    private static void ValidateActor(Actor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (actor.UserId == Guid.Empty) throw new UnauthorizedAccessException("A signed-in user is required.");
    }
}
