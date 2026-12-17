using DefaulterDetectionSystem.Models;

namespace DefaulterDetectionSystem.Interfaces;

/// <summary>Server-side record of who is signed in, so a session can be ended for real.</summary>
public interface ISessionRepository
{
    Task StartAsync(Guid sessionId, Guid userId, string browserHash, DateTime expiresUtc, CancellationToken cancellationToken);
    /// <summary>The account, or null when the session ended, expired or belongs to another browser (null hash skips that check).</summary>
    Task<ProjectUser?> FindAccountAsync(Guid sessionId, Guid userId, string? browserHash, CancellationToken cancellationToken);
    Task EndAsync(Guid sessionId, CancellationToken cancellationToken);
}
