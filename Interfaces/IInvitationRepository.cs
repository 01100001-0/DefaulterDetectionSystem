using DefaulterDetectionSystem.Models;

namespace DefaulterDetectionSystem.Interfaces;

public interface IInvitationRepository
{
    Task<EmployeeInviteResult> CreateEmployeeInvitationAsync(Guid actorId, string email, string displayName, string tokenHash, CancellationToken cancellationToken);
    Task<bool> RevokeEmployeeInvitationAsync(Guid actorId, Guid invitationId, CancellationToken cancellationToken);
    Task<InvitationDeliveryTarget?> ReplaceAsync(Actor actor, Guid id, string tokenHash, CancellationToken cancellationToken);
    Task<bool> CompleteAsync(string tokenHash, DateTimeOffset now, string displayName, string passwordHash, CancellationToken cancellationToken);
    Task RecordDeliveryAsync(Guid notificationId, bool sent, CancellationToken cancellationToken);
}
