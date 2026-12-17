using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;
using Npgsql;

namespace DefaulterDetectionSystem.DataAccess;

public sealed class SessionRepository(NpgsqlDataSource source) : ISessionRepository
{
    public Task StartAsync(Guid sessionId, Guid userId, string browserHash, DateTime expiresUtc, CancellationToken cancellationToken) =>
        source.ScalarAsync("SELECT public.sp_session_start($1,$2,$3,$4)", cancellationToken, sessionId, userId, browserHash, expiresUtc);

    public Task<ProjectUser?> FindAccountAsync(Guid sessionId, Guid userId, string? browserHash, CancellationToken cancellationToken) =>
        source.SingleAsync("SELECT * FROM public.sp_session_account($1,$2,$3::text)", UserRepository.ReadUser, cancellationToken, sessionId, userId, browserHash);

    public Task EndAsync(Guid sessionId, CancellationToken cancellationToken) =>
        source.ScalarAsync("SELECT public.sp_session_end($1)", cancellationToken, sessionId);
}
