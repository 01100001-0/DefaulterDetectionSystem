using DefaulterDetectionSystem.Models;

namespace DefaulterDetectionSystem.Interfaces;

/// <summary>Every call passes the acting user; the SQL functions re-check role and business ownership.</summary>
public interface ICaseRepository
{
    Task<Guid> AddPendingAsync(Guid actorId, CasePerson person, DefaulterCase details, IReadOnlyList<FileUpload> evidence, CancellationToken cancellationToken);
    Task<bool> InvoiceExistsAsync(Guid actorId, Guid? excludeCaseId, string invoiceReference, CancellationToken cancellationToken);
    Task<PagedResult<BusinessCaseSummary>> GetBusinessCasesAsync(Guid actorId, ReviewStatus? status, int page, CancellationToken cancellationToken);
    Task<PagedResult<BusinessCaseSummary>> GetReviewQueueAsync(Guid actorId, int page, CancellationToken cancellationToken);
    Task<BusinessCaseStats> GetBusinessStatsAsync(Guid actorId, CancellationToken cancellationToken);
    Task<CaseDetail?> GetDetailAsync(Guid actorId, Guid caseId, CancellationToken cancellationToken);
    Task<StoredFile?> GetEvidenceAsync(Guid actorId, Guid evidenceId, CancellationToken cancellationToken);
    Task<bool> UpdatePendingAsync(Guid actorId, Guid caseId, CasePerson person, DefaulterCase details,
        IReadOnlyList<Guid> removeEvidence, IReadOnlyList<FileUpload> addEvidence, long? expectedVersion, CancellationToken cancellationToken);
    Task<bool> ReviewAsync(Guid actorId, Guid caseId, ReviewStatus decision, string reason, long? expectedVersion, CancellationToken cancellationToken);
    Task<bool> UpdateSettlementAsync(Guid actorId, SettlementInput input, CancellationToken cancellationToken);
    Task<bool> UpdateDetailsAsync(Guid actorId, Guid caseId, CasePerson person, string contactAttempts, string description, long? expectedVersion, CancellationToken cancellationToken);
    /// <summary>Anonymous: approved cases for a CNIC or phone hash; the service masks names.</summary>
    Task<IReadOnlyList<PublicRecord>> PublicLookupAsync(string kind, string lookupHash, CancellationToken cancellationToken);
    Task<IReadOnlyList<(Guid PersonId, string Phone)>> GetPeopleMissingPhoneHashAsync(CancellationToken cancellationToken);
    Task SetPhoneHashAsync(Guid personId, string phoneHash, CancellationToken cancellationToken);
    Task<IReadOnlyList<CaseSearchResult>> SearchApprovedAsync(Guid actorId, string cnicLookupHash, CancellationToken cancellationToken);
}
