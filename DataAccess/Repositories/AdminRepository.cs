using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;
using Npgsql;

namespace DefaulterDetectionSystem.DataAccess;

public sealed class AdminRepository(NpgsqlDataSource source) : IAdminRepository
{
    public async Task<AdminOverview> GetOverviewAsync(Guid actorId, CancellationToken cancellationToken) =>
        Json.Read<AdminOverview>(await source.ScalarAsync("SELECT public.sp_admin_dashboard($1)", cancellationToken, actorId))
        ?? throw new InvalidOperationException("Overview is unavailable.");

    public Task<PagedResult<AdminRecord>> GetPageAsync(Guid actorId, string kind, string search, string status, int page, CancellationToken cancellationToken) =>
        source.PageAsync<AdminRecord>("SELECT public.sp_admin_records($1,$2,$3,$4,$5,$6)", page, cancellationToken, actorId, kind, search, status);

    public async Task<AdminRecord?> GetDetailAsync(Guid actorId, string kind, Guid id, CancellationToken cancellationToken) =>
        Json.Read<AdminRecord>(await source.ScalarAsync("SELECT public.sp_admin_detail($1,$2,$3)", cancellationToken, actorId, kind, id));

    public Task<StoredFile?> GetEvidenceAsync(Guid actorId, Guid id, CancellationToken cancellationToken) =>
        source.SingleAsync("SELECT * FROM public.sp_admin_evidence($1,$2)", r => new StoredFile
        { Id = id, FileName = r.GetString(0), ContentType = r.GetString(1), Bytes = r.GetFieldValue<byte[]>(2) }, cancellationToken, actorId, id);

    public async Task<ReviewerSummary> GetReviewerSummaryAsync(Guid actorId, CancellationToken cancellationToken) =>
        Json.Read<ReviewerSummary>(await source.ScalarAsync("SELECT public.sp_reviewer_summary($1)", cancellationToken, actorId)) ?? new();

    public async Task<SupportSummary> GetSupportSummaryAsync(Guid actorId, CancellationToken cancellationToken) =>
        Json.Read<SupportSummary>(await source.ScalarAsync("SELECT public.sp_support_summary($1)", cancellationToken, actorId)) ?? new();

    public async Task<bool> SetBusinessActiveAsync(Guid actorId, Guid businessId, bool isActive, CancellationToken cancellationToken) =>
        await source.ScalarAsync("SELECT public.sp_business_set_active($1,$2,$3)", cancellationToken, actorId, businessId, isActive) is true;

    public async Task<bool> RevokeInvitationAsync(Guid actorId, Guid id, CancellationToken cancellationToken) =>
        await source.ScalarAsync("SELECT public.sp_admin_invitation_revoke($1,$2,$3)", cancellationToken, actorId, id, Guid.NewGuid()) is true;
}
