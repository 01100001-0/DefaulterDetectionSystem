using System.Security.Cryptography;
using System.Text;
using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;

namespace DefaulterDetectionSystem.Services;

/// <summary>
/// Signed-in sessions. Every request checks the session on the server, so a copied cookie stops working after
/// sign-out, after 8 hours, or as soon as it is used from a different browser.
/// </summary>
public sealed class SessionService(ISessionRepository sessions, TimeProvider time)
{
    public static readonly TimeSpan MaximumLifetime = TimeSpan.FromHours(8);

    public async Task<Guid> StartAsync(Guid userId, string? userAgent, CancellationToken cancellationToken = default)
    {
        var id = Guid.NewGuid();
        await sessions.StartAsync(id, userId, HashBrowser(userAgent), (time.GetUtcNow() + MaximumLifetime).UtcDateTime, cancellationToken);
        return id;
    }

    public Task<ProjectUser?> FindAccountAsync(Guid sessionId, Guid userId, string? userAgent, CancellationToken cancellationToken = default) =>
        sessions.FindAccountAsync(sessionId, userId, HashBrowser(userAgent), cancellationToken);

    /// <summary>For an open Blazor page, which has no request headers to compare.</summary>
    public Task<ProjectUser?> FindAccountAsync(Guid sessionId, Guid userId, CancellationToken cancellationToken = default) =>
        sessions.FindAccountAsync(sessionId, userId, null, cancellationToken);

    public Task EndAsync(Guid sessionId, CancellationToken cancellationToken = default) => sessions.EndAsync(sessionId, cancellationToken);

    private static string HashBrowser(string? userAgent) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(userAgent ?? "")));
}
