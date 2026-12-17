using DefaulterDetectionSystem.Models;

namespace DefaulterDetectionSystem.Services;

/// <summary>
/// The one place services check who is calling. Each SQL function repeats the check inside its transaction,
/// so this is the first of two locks, not the only one.
/// </summary>
internal static class RoleGuard
{
    public static Actor Require(Actor actor, params string[] roles)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (actor.UserId == Guid.Empty || !roles.Contains(actor.Role)) throw new UnauthorizedAccessException("You do not have access to this action.");
        return actor;
    }

    /// <summary>A signed-in user of a business (any business role unless narrowed).</summary>
    public static Actor RequireBusinessUser(Actor actor, params string[] roles)
    {
        Require(actor, roles.Length > 0 ? roles : [ProjectRoles.BusinessPrimeAdmin, ProjectRoles.BusinessEmployee]);
        if ((actor.BusinessId ?? Guid.Empty) == Guid.Empty) throw new UnauthorizedAccessException("A business account is required.");
        return actor;
    }
}
