using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;
using Npgsql;

namespace DefaulterDetectionSystem.DataAccess;

public sealed class CaseRepository(NpgsqlDataSource source) : ICaseRepository
{
    public async Task<Guid> AddPendingAsync(Guid actorId, CasePerson p, DefaulterCase c, IReadOnlyList<FileUpload> evidence, CancellationToken cancellationToken) =>
        await source.ScalarAsync("SELECT public.sp_case_submit($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14,$15,$16,$17,$18)", cancellationToken,
            [actorId, c.Id, .. PersonArgs(p), .. FactArgs(c),
             evidence.Select(e => e.FileName).ToArray(), evidence.Select(e => EvidenceRules.ContentTypeFor(e.FileName)).ToArray(), evidence.Select(e => e.Content).ToArray()])
            is Guid id ? id : throw new InvalidOperationException("The database did not return a case ID.");

    public async Task<bool> InvoiceExistsAsync(Guid actorId, Guid? excludeCaseId, string invoiceReference, CancellationToken cancellationToken) =>
        await source.ScalarAsync("SELECT public.sp_case_invoice_exists($1,$2::uuid,$3)", cancellationToken, actorId, excludeCaseId, invoiceReference) is true;

    public Task<PagedResult<BusinessCaseSummary>> GetBusinessCasesAsync(Guid actorId, ReviewStatus? status, int page, CancellationToken cancellationToken) =>
        source.PageAsync<BusinessCaseSummary>("SELECT public.sp_case_list($1,'business',$2,$3,$4)", page, cancellationToken, actorId, status?.ToString() ?? "");

    public Task<PagedResult<BusinessCaseSummary>> GetReviewQueueAsync(Guid actorId, int page, CancellationToken cancellationToken) =>
        source.PageAsync<BusinessCaseSummary>("SELECT public.sp_case_list($1,'review','',$2,$3)", page, cancellationToken, actorId);

    public async Task<BusinessCaseStats> GetBusinessStatsAsync(Guid actorId, CancellationToken cancellationToken) =>
        Json.Read<BusinessCaseStats>(await source.ScalarAsync("SELECT public.sp_business_case_stats($1)", cancellationToken, actorId)) ?? new();

    public async Task<CaseDetail?> GetDetailAsync(Guid actorId, Guid caseId, CancellationToken cancellationToken) =>
        Json.Read<CaseDetail>(await source.ScalarAsync("SELECT public.sp_case_detail($1,$2)", cancellationToken, actorId, caseId));

    public Task<StoredFile?> GetEvidenceAsync(Guid actorId, Guid evidenceId, CancellationToken cancellationToken) =>
        source.SingleAsync("SELECT * FROM public.sp_case_evidence($1,$2)", r => new StoredFile
        { Id = evidenceId, FileName = r.GetString(0), ContentType = r.GetString(1), Bytes = r.GetFieldValue<byte[]>(2) }, cancellationToken, actorId, evidenceId);

    public async Task<bool> UpdatePendingAsync(Guid actorId, Guid caseId, CasePerson p, DefaulterCase c,
        IReadOnlyList<Guid> removeEvidence, IReadOnlyList<FileUpload> addEvidence, long? expectedVersion, CancellationToken cancellationToken) =>
        await source.ScalarAsync("SELECT public.sp_case_update_pending($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14,$15,$16,$17,$18,$19,$20::bigint)", cancellationToken,
            [actorId, caseId, .. PersonArgs(p), .. FactArgs(c), removeEvidence.ToArray(),
             addEvidence.Select(e => e.FileName).ToArray(), addEvidence.Select(e => EvidenceRules.ContentTypeFor(e.FileName)).ToArray(), addEvidence.Select(e => e.Content).ToArray(), expectedVersion]) is true;

    public async Task<bool> ReviewAsync(Guid actorId, Guid caseId, ReviewStatus decision, string reason, long? expectedVersion, CancellationToken cancellationToken) =>
        await source.ScalarAsync("SELECT public.sp_case_review($1,$2,$3,$4,$5::bigint)", cancellationToken, actorId, caseId, decision.ToString(), reason, expectedVersion) is true;

    public async Task<IReadOnlyList<CaseSearchResult>> SearchApprovedAsync(Guid actorId, string cnicLookupHash, CancellationToken cancellationToken) =>
        await source.ListAsync("SELECT * FROM public.sp_cnic_search($1,$2)", r => new CaseSearchResult
        {
            CaseId = r.GetGuid(0), BusinessId = r.GetGuid(1), PersonName = r.GetString(2), ReportingBusiness = r.GetString(3),
            SubmittedBy = r.GetString(4), ProductName = r.GetString(5), InvoiceReference = r.GetString(6),
            PurchaseDate = r.GetDateTime(7), OriginalAmount = r.GetDecimal(8), Status = Enum.Parse<ReviewStatus>(r.GetString(9)), EvidenceCount = r.GetInt32(10),
            SettlementStatus = Enum.Parse<SettlementStatus>(r.GetString(11)), AmountPaid = r.GetDecimal(12)
        }, cancellationToken, actorId, cnicLookupHash);

    public async Task<bool> UpdateSettlementAsync(Guid actorId, SettlementInput input, CancellationToken cancellationToken) =>
        await source.ScalarAsync("SELECT public.sp_case_settlement_update($1,$2,$3::numeric,$4,$5,$6::bigint)", cancellationToken,
            actorId, input.CaseId, input.AmountPaid, input.MarkFullyPaid, input.Note ?? "", input.Version) is true;

    public async Task<bool> UpdateDetailsAsync(Guid actorId, Guid caseId, CasePerson person, string contactAttempts, string description, long? expectedVersion, CancellationToken cancellationToken) =>
        await source.ScalarAsync("SELECT public.sp_case_update_details($1,$2,$3,$4::text,$5,$6,$7,$8::bigint)", cancellationToken,
            actorId, caseId, person.PhoneNumber ?? "", person.PhoneLookupHash, person.CompleteAddress ?? "", contactAttempts, description, expectedVersion) is true;

    public async Task<IReadOnlyList<PublicRecord>> PublicLookupAsync(string kind, string lookupHash, CancellationToken cancellationToken) =>
        await source.ListAsync("SELECT * FROM public.sp_public_lookup($1,$2)", r => new PublicRecord
        {
            PersonName = r.GetString(0), ProductCategory = r.GetString(1), PurchaseDate = r.GetDateTime(2), OriginalAmount = r.GetDecimal(3),
            AmountPaid = r.GetDecimal(4), Status = Enum.Parse<SettlementStatus>(r.GetString(5)), BusinessCity = r.GetString(6),
            ReportedDate = r.GetDateTime(7), SettlementUpdatedDate = r.IsDBNull(8) ? null : r.GetDateTime(8)
        }, cancellationToken, kind, lookupHash);

    public async Task<IReadOnlyList<(Guid PersonId, string Phone)>> GetPeopleMissingPhoneHashAsync(CancellationToken cancellationToken) =>
        await source.ListAsync("SELECT * FROM public.sp_people_missing_phone_hash()", r => (r.GetGuid(0), r.GetString(1)), cancellationToken);

    public async Task SetPhoneHashAsync(Guid personId, string phoneHash, CancellationToken cancellationToken) =>
        await source.ScalarAsync("SELECT public.sp_person_set_phone_hash($1,$2)", cancellationToken, personId, phoneHash);

    private static object?[] PersonArgs(CasePerson p) => [p.FullName, p.EncryptedCnic, p.CnicLookupHash, p.PhoneNumber, p.CompleteAddress, p.PhoneLookupHash];

    // DateOnly maps to PostgreSQL date.
    private static object?[] FactArgs(DefaulterCase c) =>
        [c.ProductName, c.ProductCategory, c.InvoiceReference, DateOnly.FromDateTime(c.PurchaseDate), c.OriginalAmount, c.ContactAttempts, c.Description];
}
