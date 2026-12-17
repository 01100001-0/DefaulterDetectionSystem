using DefaulterDetectionSystem.Models;

namespace DefaulterDetectionSystem.Interfaces;

public interface IUserRepository
{
    Task<ProjectUser?> FindByEmailAsync(string email, CancellationToken cancellationToken);
    Task<ProjectUser?> FindByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<AccountOverview?> FindOverviewByIdAsync(Guid userId, CancellationToken cancellationToken);
    Task<TeamView?> GetTeamAsync(Guid actorId, Guid businessId, CancellationToken cancellationToken);
    Task<bool> ResetStaffPasswordAsync(Guid actorId, Guid targetId, string newHash, CancellationToken cancellationToken);
    Task<BusinessProfile?> GetBusinessProfileAsync(Guid actorId, CancellationToken cancellationToken);
    Task<bool> UpdateBusinessProfileAsync(Guid actorId, BusinessProfileInput input, CancellationToken cancellationToken);
    /// <summary>Who to email, or null (unknown/inactive email or a link sent moments ago).</summary>
    Task<InvitationDeliveryTarget?> RequestPasswordResetAsync(string email, string tokenHash, CancellationToken cancellationToken);
    Task<bool> CompletePasswordResetAsync(string tokenHash, string newHash, CancellationToken cancellationToken);
    Task<bool> LockAsync(Guid actorId, Guid targetId, CancellationToken cancellationToken);
    Task<bool> UnlockAsync(Guid actorId, Guid targetId, CancellationToken cancellationToken);
    Task<bool> ChangePasswordAsync(Guid id, string expectedHash, string newHash, CancellationToken cancellationToken);
    /// <summary>Replaces an old-strength hash of the same password without signing anyone out.</summary>
    Task UpgradePasswordHashAsync(Guid id, string expectedHash, string newHash, CancellationToken cancellationToken);
    Task<bool> RecordLoginAsync(Guid id, string expectedHash, bool passwordValid, CancellationToken cancellationToken);
    Task<bool> CreateFirstAdminAsync(ProjectUser user, CancellationToken cancellationToken);
    Task<Guid> CreateStaffAsync(Actor actor, ProjectUser user, CancellationToken cancellationToken);
    Task<bool> UpdateActiveStatusAsync(Actor actor, Guid targetUserId, bool isActive, CancellationToken cancellationToken);
}
