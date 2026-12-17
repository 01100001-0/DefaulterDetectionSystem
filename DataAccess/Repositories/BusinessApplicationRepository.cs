using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;
using Npgsql;

namespace DefaulterDetectionSystem.DataAccess;

public sealed class BusinessApplicationRepository(NpgsqlDataSource source) : IBusinessApplicationRepository
{
    public async Task<Guid?> AddPendingAsync(BusinessRegistrationApplication a, IReadOnlyList<FileUpload> documents, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(a);
        return await source.ScalarAsync("SELECT public.sp_businessapplication_submit($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14,$15)", cancellationToken,
            a.Id, a.BusinessName, a.RegistrationNumber, a.BusinessEmail, a.BusinessPhone, a.BusinessAddress, a.City,
            a.RepresentativeName, a.EncryptedRepresentativeCnic, a.RepresentativeCnicLookupHash, a.RepresentativeEmail, a.RepresentativePhone,
            documents.Select(d => d.FileName).ToArray(), documents.Select(d => EvidenceRules.ContentTypeFor(d.FileName)).ToArray(),
            documents.Select(d => d.Content).ToArray()) as Guid?;
    }

    public Task<PagedResult<BusinessApplicationQueueItem>> GetQueueAsync(Guid actorId, int page, CancellationToken cancellationToken) =>
        source.PageAsync<BusinessApplicationQueueItem>("SELECT public.sp_application_review_queue($1,$2,$3)", page, cancellationToken, actorId);

    public async Task<ApplicationDetail?> GetDetailAsync(Guid actorId, Guid applicationId, CancellationToken cancellationToken) =>
        Json.Read<ApplicationDetail>(await source.ScalarAsync("SELECT public.sp_application_detail($1,$2)", cancellationToken, actorId, applicationId));

    public Task<StoredFile?> GetDocumentAsync(Guid actorId, Guid documentId, CancellationToken cancellationToken) =>
        source.SingleAsync("SELECT * FROM public.sp_application_document($1,$2)", r => new StoredFile
        { Id = documentId, FileName = r.GetString(0), ContentType = r.GetString(1), Bytes = r.GetFieldValue<byte[]>(2) }, cancellationToken, actorId, documentId);

    public async Task<ReviewResult> ReviewAsync(Guid actorId, Guid applicationId, ReviewStatus decision, string reason, string invitationTokenHash, CancellationToken cancellationToken) =>
        Json.Read<ReviewResult>(await source.ScalarAsync("SELECT public.sp_application_review($1,$2,$3,$4,$5)", cancellationToken,
            actorId, applicationId, decision.ToString(), reason, invitationTokenHash)) ?? new ReviewResult();
}
