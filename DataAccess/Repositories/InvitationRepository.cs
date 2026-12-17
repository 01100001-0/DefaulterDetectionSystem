using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;
using Npgsql;

namespace DefaulterDetectionSystem.DataAccess;

public sealed class InvitationRepository(NpgsqlDataSource source) : IInvitationRepository
{

    public async Task<EmployeeInviteResult> CreateEmployeeInvitationAsync(Guid actorId, string email, string displayName, string tokenHash, CancellationToken cancellationToken) =>
        Json.Read<EmployeeInviteResult>(await source.ScalarAsync("SELECT public.sp_employee_invite($1,$2,$3,$4)", cancellationToken,
            actorId, email, displayName, tokenHash)) ?? throw new InvalidOperationException("The database returned no invitation result.");

    public async Task<bool> RevokeEmployeeInvitationAsync(Guid actorId, Guid invitationId, CancellationToken cancellationToken) =>
        await source.ScalarAsync("SELECT public.sp_employee_invitation_revoke($1,$2)", cancellationToken, actorId, invitationId) is true;

    public async Task<InvitationDeliveryTarget?> ReplaceAsync(Actor actor, Guid id, string tokenHash, CancellationToken cancellationToken) =>
        Json.Read<InvitationDeliveryTarget>(await source.ScalarAsync("SELECT public.sp_invitation_replace($1,$2,$3,$4,$5)", cancellationToken,
            actor.UserId, id, tokenHash, Guid.NewGuid(), Guid.NewGuid()));

    public async Task<bool> CompleteAsync(string tokenHash, DateTimeOffset now, string displayName, string passwordHash, CancellationToken cancellationToken) =>
        await source.ScalarAsync("SELECT public.sp_invitation_complete($1,$2,$3,$4,$5)", cancellationToken,
            tokenHash, now.UtcDateTime, displayName, passwordHash, Guid.NewGuid()) is true;

    public Task RecordDeliveryAsync(Guid notificationId, bool sent, CancellationToken cancellationToken) =>
        source.ScalarAsync("SELECT public.sp_invitation_record_delivery($1,$2)", cancellationToken, notificationId, sent);
}
