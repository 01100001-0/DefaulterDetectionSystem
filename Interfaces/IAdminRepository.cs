using DefaulterDetectionSystem.Models;

namespace DefaulterDetectionSystem.Interfaces;

public interface IAdminRepository
{
    Task<AdminOverview> GetOverviewAsync(Guid actorId, CancellationToken cancellationToken);
    Task<PagedResult<AdminRecord>> GetPageAsync(Guid actorId, string kind, string search, string status, int page, CancellationToken cancellationToken);
    Task<AdminRecord?> GetDetailAsync(Guid actorId, string kind, Guid id, CancellationToken cancellationToken);
    Task<StoredFile?> GetEvidenceAsync(Guid actorId, Guid id, CancellationToken cancellationToken);
    Task<ReviewerSummary> GetReviewerSummaryAsync(Guid actorId, CancellationToken cancellationToken);
    Task<SupportSummary> GetSupportSummaryAsync(Guid actorId, CancellationToken cancellationToken);
    Task<bool> SetBusinessActiveAsync(Guid actorId, Guid businessId, bool isActive, CancellationToken cancellationToken);
    Task<bool> RevokeInvitationAsync(Guid actorId, Guid id, CancellationToken cancellationToken);
}
