using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;
namespace DefaulterDetectionSystem.Services;

public sealed class AdminRecordsService(IAdminRepository repository)
{
    public static readonly string[] Kinds = ["staff", "users", "applications", "businesses", "cases", "invitations", "emails", "audit"];

    /// <summary>The read-only slice a SupportAgent may open; the database enforces the same list.</summary>
    public static readonly string[] SupportKinds = ["users", "invitations", "emails"];

    public static bool CanView(string role, string kind) =>
        role == ProjectRoles.PlatformAdmin ? Kinds.Contains(kind) : role == ProjectRoles.SupportAgent && SupportKinds.Contains(kind);

    public Task<PagedResult<AdminRecord>> GetPageAsync(Actor actor, string kind, string? search, string? status, int page, CancellationToken cancellationToken = default)
    {
        Validate(actor, kind);
        if ((search?.Length ?? 0) > 150 || (status?.Length ?? 0) > 50 || page is < 1 or > 100000)
            throw new ArgumentException("Use a shorter search and a valid page number.");
        return repository.GetPageAsync(actor.UserId, kind, search?.Trim() ?? "", status?.Trim() ?? "", page, cancellationToken);
    }

    public Task<AdminRecord?> GetDetailAsync(Actor actor, string kind, Guid id, CancellationToken cancellationToken = default)
    {
        Validate(actor, kind);
        if (id == Guid.Empty) throw new ArgumentException("Record ID is required.");
        return repository.GetDetailAsync(actor.UserId, kind, id, cancellationToken);
    }

    public Task<StoredFile?> GetEvidenceAsync(Actor actor, Guid id, CancellationToken cancellationToken = default)
    {
        Validate(actor, "cases", adminOnly: true);
        if (id == Guid.Empty) throw new ArgumentException("Evidence ID is required.");
        return repository.GetEvidenceAsync(actor.UserId, id, cancellationToken);
    }

    public Task<bool> RevokeInvitationAsync(Actor actor, Guid id, CancellationToken cancellationToken = default)
    {
        Validate(actor, "invitations", adminOnly: true);
        if (id == Guid.Empty) throw new ArgumentException("Invitation ID is required.");
        return repository.RevokeInvitationAsync(actor.UserId, id, cancellationToken);
    }

    private static void Validate(Actor actor, string kind, bool adminOnly = false)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (!Kinds.Contains(kind, StringComparer.Ordinal)) throw new ArgumentException("Unknown record category.");
        if (actor.UserId == Guid.Empty || !CanView(actor.Role, kind) || (adminOnly && actor.Role != ProjectRoles.PlatformAdmin))
            throw new UnauthorizedAccessException("You do not have access to these records.");
    }
}
