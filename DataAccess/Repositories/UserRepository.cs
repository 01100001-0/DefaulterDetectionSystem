using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;
using Npgsql;

namespace DefaulterDetectionSystem.DataAccess;

public sealed class UserRepository(NpgsqlDataSource source) : IUserRepository
{
    public Task<ProjectUser?> FindByEmailAsync(string email, CancellationToken cancellationToken) =>
        source.SingleAsync("SELECT * FROM public.sp_account_find_email($1)", ReadUser, cancellationToken, email);

    public Task<ProjectUser?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        source.SingleAsync("SELECT * FROM public.sp_account_find_id($1)", ReadUser, cancellationToken, id);

    public Task<AccountOverview?> FindOverviewByIdAsync(Guid userId, CancellationToken cancellationToken) =>
        source.SingleAsync("SELECT * FROM public.sp_account_find_id($1)", ReadOverview, cancellationToken, userId);

    public async Task<TeamView?> GetTeamAsync(Guid actorId, Guid businessId, CancellationToken cancellationToken) =>
        Json.Read<TeamView>(await source.ScalarAsync("SELECT public.sp_team($1,$2)", cancellationToken, actorId, businessId));

    public async Task<bool> ResetStaffPasswordAsync(Guid actorId, Guid targetId, string newHash, CancellationToken cancellationToken) =>
        await source.ScalarAsync("SELECT public.sp_staff_reset_password($1,$2,$3)", cancellationToken, actorId, targetId, newHash) is true;

    public async Task<BusinessProfile?> GetBusinessProfileAsync(Guid actorId, CancellationToken cancellationToken) =>
        Json.Read<BusinessProfile>(await source.ScalarAsync("SELECT public.sp_business_profile($1)", cancellationToken, actorId));

    public async Task<bool> UpdateBusinessProfileAsync(Guid actorId, BusinessProfileInput input, CancellationToken cancellationToken) =>
        await source.ScalarAsync("SELECT public.sp_business_update_profile($1,$2,$3,$4,$5)", cancellationToken,
            actorId, input.Email, input.Phone, input.Address, input.City) is true;

    public async Task<InvitationDeliveryTarget?> RequestPasswordResetAsync(string email, string tokenHash, CancellationToken cancellationToken) =>
        Json.Read<InvitationDeliveryTarget>(await source.ScalarAsync("SELECT public.sp_password_reset_request($1,$2)", cancellationToken, email, tokenHash));

    public async Task<bool> CompletePasswordResetAsync(string tokenHash, string newHash, CancellationToken cancellationToken) =>
        await source.ScalarAsync("SELECT public.sp_password_reset_complete($1,$2)", cancellationToken, tokenHash, newHash) is true;

    public async Task<bool> LockAsync(Guid actorId, Guid targetId, CancellationToken cancellationToken) =>
        await source.ScalarAsync("SELECT public.sp_account_lock($1,$2)", cancellationToken, actorId, targetId) is true;

    public async Task<bool> UnlockAsync(Guid actorId, Guid targetId, CancellationToken cancellationToken) =>
        await source.ScalarAsync("SELECT public.sp_account_unlock($1,$2)", cancellationToken, actorId, targetId) is true;

    public async Task<bool> ChangePasswordAsync(Guid id, string expectedHash, string newHash, CancellationToken cancellationToken) =>
        await source.ScalarAsync("SELECT public.sp_account_change_password($1,$2,$3)", cancellationToken, id, expectedHash, newHash) is true;

    public Task UpgradePasswordHashAsync(Guid id, string expectedHash, string newHash, CancellationToken cancellationToken) =>
        source.ScalarAsync("SELECT public.sp_account_upgrade_hash($1,$2,$3)", cancellationToken, id, expectedHash, newHash);

    public async Task<bool> RecordLoginAsync(Guid id, string expectedHash, bool passwordValid, CancellationToken cancellationToken) =>
        await source.ScalarAsync("SELECT public.sp_account_record_login($1,$2,$3)", cancellationToken, id, expectedHash, passwordValid) is true;

    public async Task<bool> CreateFirstAdminAsync(ProjectUser user, CancellationToken cancellationToken) =>
        await source.ScalarAsync("SELECT public.sp_account_create_first_admin($1,$2,$3,$4)", cancellationToken,
            user.Id, user.Email, user.DisplayName, user.PasswordHash) is true;

    public async Task<Guid> CreateStaffAsync(Actor actor, ProjectUser user, CancellationToken cancellationToken) =>
        await source.ScalarAsync("SELECT public.sp_staff_create($1,$2,$3,$4,$5,$6,$7)", cancellationToken,
            actor.UserId, user.Id, user.DisplayName, user.Email, user.PasswordHash, user.RoleName, Guid.NewGuid()) is Guid id ? id : Guid.Empty;

    public async Task<bool> UpdateActiveStatusAsync(Actor actor, Guid targetUserId, bool isActive, CancellationToken cancellationToken) =>
        await source.ScalarAsync("SELECT public.sp_account_set_active($1,$2,$3,$4)", cancellationToken,
            actor.UserId, targetUserId, isActive, Guid.NewGuid()) is true;

    internal static ProjectUser ReadUser(NpgsqlDataReader r) => new()
    {
        Id = r.GetGuid(0), BusinessId = r.GetNullableGuid(1), DisplayName = r.GetString(2), Email = r.GetString(3),
        PasswordHash = r.GetString(4), RoleName = r.GetString(5), IsActive = r.GetBoolean(6), UpdatedDate = r.GetDateTime(7)
    };

    private static AccountOverview ReadOverview(NpgsqlDataReader r) => new()
    {
        UserId = r.GetGuid(0), BusinessId = r.GetNullableGuid(1), DisplayName = r.GetString(2),
        Email = r.GetString(3), RoleName = r.GetString(5), IsActive = r.GetBoolean(6)
    };
}
