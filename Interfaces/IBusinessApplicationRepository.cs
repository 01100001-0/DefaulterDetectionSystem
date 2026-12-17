using DefaulterDetectionSystem.Models;

namespace DefaulterDetectionSystem.Interfaces;

public interface IBusinessApplicationRepository
{
    /// <summary>Null when the registration number is already registered or waiting for review.</summary>
    Task<Guid?> AddPendingAsync(BusinessRegistrationApplication application, IReadOnlyList<FileUpload> documents, CancellationToken cancellationToken);
    Task<PagedResult<BusinessApplicationQueueItem>> GetQueueAsync(Guid actorId, int page, CancellationToken cancellationToken);
    Task<ApplicationDetail?> GetDetailAsync(Guid actorId, Guid applicationId, CancellationToken cancellationToken);
    Task<StoredFile?> GetDocumentAsync(Guid actorId, Guid documentId, CancellationToken cancellationToken);
    /// <summary>One decision covers the business and its representative.</summary>
    Task<ReviewResult> ReviewAsync(Guid actorId, Guid applicationId, ReviewStatus decision, string reason, string invitationTokenHash, CancellationToken cancellationToken);
}
