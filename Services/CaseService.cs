using System.Security.Cryptography;
using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;

namespace DefaulterDetectionSystem.Services;

/// <summary>
/// Defaulter cases end to end: business users submit, list and edit pending cases; CaseVerifier approves or
/// rejects; business users search approved cases by CNIC. CNICs are encrypted at rest and searched by HMAC hash.
/// </summary>
public sealed class CaseService(ICaseRepository repository, ICnicProtector protector, ICnicLookupHasher hasher)
{
    public async Task<Guid> SubmitAsync(Actor actor, CaseSubmission input, IReadOnlyList<FileUpload> evidence, CancellationToken cancellationToken = default)
    {
        RoleGuard.RequireBusinessUser(actor);
        await ThrowIfInvalidAsync(actor, null, input, evidence, cancellationToken);
        var (person, details) = Protect(input);
        details.Id = Guid.NewGuid();
        return await repository.AddPendingAsync(actor.UserId, person, details, evidence, cancellationToken);
    }

    public Task<bool> UpdatePendingAsync(Actor actor, Guid caseId, CaseSubmission input, CancellationToken cancellationToken = default) =>
        UpdatePendingAsync(actor, caseId, input, [], [], null, cancellationToken);

    /// <summary>
    /// Edits a pending case; may also remove existing evidence and add new files (at most three in total).
    /// Returns false if it is no longer pending or somebody changed it after expectedVersion was read.
    /// </summary>
    public async Task<bool> UpdatePendingAsync(Actor actor, Guid caseId, CaseSubmission input, IReadOnlyList<Guid> removeEvidence,
        IReadOnlyList<FileUpload> addEvidence, long? expectedVersion = null, CancellationToken cancellationToken = default)
    {
        RoleGuard.RequireBusinessUser(actor);
        if (caseId == Guid.Empty) throw new ArgumentException("Case ID is required.", nameof(caseId));
        await ThrowIfInvalidAsync(actor, caseId, input, addEvidence, cancellationToken);
        var (person, details) = Protect(input);
        return await repository.UpdatePendingAsync(actor.UserId, caseId, person, details, removeEvidence, addEvidence, expectedVersion, cancellationToken);
    }

    public Task<PagedResult<BusinessCaseSummary>> GetBusinessCasesAsync(Actor actor, ReviewStatus? status = null, int page = 1, CancellationToken cancellationToken = default) =>
        repository.GetBusinessCasesAsync(RoleGuard.RequireBusinessUser(actor).UserId, status, page, cancellationToken);

    public Task<PagedResult<BusinessCaseSummary>> GetReviewQueueAsync(Actor actor, int page = 1, CancellationToken cancellationToken = default) =>
        repository.GetReviewQueueAsync(RoleGuard.Require(actor, ProjectRoles.CaseVerifier, ProjectRoles.PlatformAdmin).UserId, page, cancellationToken);

    public Task<BusinessCaseStats> GetBusinessStatsAsync(Actor actor, CancellationToken cancellationToken = default) =>
        repository.GetBusinessStatsAsync(RoleGuard.RequireBusinessUser(actor).UserId, cancellationToken);

    public async Task<CaseDetail?> GetDetailAsync(Actor actor, Guid caseId, CancellationToken cancellationToken = default)
    {
        RoleGuard.Require(actor, ProjectRoles.BusinessPrimeAdmin, ProjectRoles.BusinessEmployee, ProjectRoles.CaseVerifier, ProjectRoles.PlatformAdmin);
        var detail = await repository.GetDetailAsync(actor.UserId, caseId, cancellationToken);
        if (detail is not null) detail.Cnic = TryDecrypt(detail.EncryptedCnic);
        return detail;
    }

    public Task<StoredFile?> GetEvidenceAsync(Actor actor, Guid evidenceId, CancellationToken cancellationToken = default) =>
        repository.GetEvidenceAsync(RoleGuard.Require(actor, ProjectRoles.BusinessPrimeAdmin, ProjectRoles.BusinessEmployee,
            ProjectRoles.CaseVerifier, ProjectRoles.PlatformAdmin).UserId, evidenceId, cancellationToken);

    /// <summary>The same rule the database applies; used by pages to decide whether to show the Edit action.</summary>
    public static bool CanEdit(Actor actor, CaseDetail detail) =>
        actor.BusinessId is { } businessId &&
        WorkflowRules.CanEditCase(actor.Role, businessId, detail.BusinessId, actor.UserId, detail.SubmittedByUserId, detail.Status);

    /// <summary>expectedVersion is the version the verifier actually read; a case edited since then is not decided.</summary>
    public async Task<bool> ReviewAsync(Actor actor, Guid caseId, ReviewStatus decision, string? reason, long? expectedVersion = null, CancellationToken cancellationToken = default)
    {
        RoleGuard.Require(actor, ProjectRoles.CaseVerifier);
        if (caseId == Guid.Empty) throw new ArgumentException("Case ID is required.", nameof(caseId));
        if (decision is not (ReviewStatus.Approved or ReviewStatus.Rejected)) throw new ArgumentException("Choose Approve or Reject.", nameof(decision));
        if (decision == ReviewStatus.Rejected && string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("A rejection reason is required.", nameof(reason));
        TextRules.Require(reason, "Reason", FieldLimits.Reason, required: false);
        return await repository.ReviewAsync(actor.UserId, caseId, decision, reason?.Trim() ?? "", expectedVersion, cancellationToken);
    }

    public async Task<CnicSearchResult> SearchAsync(Actor actor, string? cnic, CancellationToken cancellationToken = default)
    {
        RoleGuard.RequireBusinessUser(actor);
        if (!CnicRules.TryNormalize(cnic, out var normalized)) throw new ArgumentException(CnicRules.Check(cnic));
        var cases = await repository.SearchApprovedAsync(actor.UserId, hasher.CreateLookupHash(normalized), cancellationToken);
        return new CnicSearchResult
        {
            Cnic = CnicRules.Format(normalized),
            // Defence in depth: never show anything but approved cases, newest purchase first.
            Cases = cases.Where(c => WorkflowRules.IsSearchVisible(c.Status)).OrderByDescending(c => c.PurchaseDate).ToList()
        };
    }

    /// <summary>Same rule as the database: the reporting business, on an approved case (prime admin any, employee their own).</summary>
    public static bool CanUpdateSettlement(Actor actor, CaseDetail detail) =>
        detail.Status == ReviewStatus.Approved && actor.BusinessId == detail.BusinessId &&
        (actor.Role == ProjectRoles.BusinessPrimeAdmin || (actor.Role == ProjectRoles.BusinessEmployee && actor.UserId == detail.SubmittedByUserId));

    /// <summary>
    /// Records how much has been paid in total. The status follows from the amount. Returns false if not allowed,
    /// nothing changed, or somebody else changed the case after <see cref="SettlementInput.Version"/> was read.
    /// </summary>
    public Task<bool> UpdateSettlementAsync(Actor actor, SettlementInput input, CancellationToken cancellationToken = default)
    {
        RoleGuard.RequireBusinessUser(actor);
        ArgumentNullException.ThrowIfNull(input);
        if (input.CaseId == Guid.Empty) throw new ArgumentException("Case ID is required.", nameof(input));
        if (!input.MarkFullyPaid)
        {
            if (input.AmountPaid is not { } paid) throw new ArgumentException("Enter the amount paid so far.", nameof(input));
            if (paid < 0 || paid > FieldLimits.Amount || decimal.Round(paid, 2) != paid) throw new ArgumentException("Enter an amount of zero or more, with at most two decimals.", nameof(input));
        }
        TextRules.Require(input.Note, "Note", FieldLimits.Reason, required: false);
        return repository.UpdateSettlementAsync(actor.UserId, input, cancellationToken);
    }

    /// <summary>Changes the contact details and story of an approved case. The facts a verifier approved stay locked.</summary>
    public Task<bool> UpdateDetailsAsync(Actor actor, CaseDetailsInput input, CancellationToken cancellationToken = default)
    {
        RoleGuard.RequireBusinessUser(actor);
        ArgumentNullException.ThrowIfNull(input);
        if (input.CaseId == Guid.Empty) throw new ArgumentException("Case ID is required.", nameof(input));
        var phone = PhoneRules.Combine(input.PhoneCountry, input.PhoneNumber);
        var errors = TextRules.Collect(
            string.IsNullOrWhiteSpace(phone) ? null : PhoneRules.Check(phone),
            TextRules.Check(input.CompleteAddress, "Address", FieldLimits.Address, required: false),
            TextRules.Check(input.ContactAttempts, "Contact attempts", FieldLimits.ContactAttempts),
            TextRules.Check(input.Description, "Description", FieldLimits.Description));
        if (errors.Count != 0) throw new ArgumentException(string.Join(" ", errors), nameof(input));
        var person = new CasePerson
        {
            PhoneNumber = string.IsNullOrWhiteSpace(phone) ? "" : PhoneRules.Format(phone), CompleteAddress = input.CompleteAddress?.Trim() ?? "",
            PhoneLookupHash = PhoneRules.TryNormalize(phone, out var normalized) ? hasher.CreatePhoneLookupHash(normalized) : null
        };
        return repository.UpdateDetailsAsync(actor.UserId, input.CaseId, person, input.ContactAttempts.Trim(), input.Description.Trim(), input.Version, cancellationToken);
    }

    /// <summary>Setup only: phone hashes for cases saved before phone search existed (the hash key lives in the app).</summary>
    public async Task<int> BackfillPhoneHashesAsync(CancellationToken cancellationToken = default)
    {
        var count = 0;
        foreach (var (personId, phone) in await repository.GetPeopleMissingPhoneHashAsync(cancellationToken))
        {
            if (!PhoneRules.TryNormalize(phone, out var normalized)) continue;
            await repository.SetPhoneHashAsync(personId, hasher.CreatePhoneLookupHash(normalized), cancellationToken);
            count++;
        }
        return count;
    }

    private async Task ThrowIfInvalidAsync(Actor actor, Guid? editedCaseId, CaseSubmission input, IReadOnlyList<FileUpload> evidence, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var invoiceUsed = TextRules.Check(input.InvoiceReference, "Invoice", FieldLimits.Invoice) is null &&
                          await repository.InvoiceExistsAsync(actor.UserId, editedCaseId, input.InvoiceReference, cancellationToken);
        var errors = SubmissionValidation.ValidateCase(input, invoiceUsed).Concat(EvidenceRules.Validate(evidence, required: false)).ToList();
        if (errors.Count != 0) throw new ArgumentException(string.Join(" ", errors), nameof(input));
    }

    private (CasePerson, DefaulterCase) Protect(CaseSubmission input)
    {
        CnicRules.TryNormalize(input.Cnic, out var cnic);
        var person = new CasePerson
        {
            FullName = input.FullName.Trim(), EncryptedCnic = protector.Encrypt(cnic), CnicLookupHash = hasher.CreateLookupHash(cnic),
            PhoneNumber = PhoneRules.Format(input.PhoneNumber), CompleteAddress = input.CompleteAddress?.Trim(),
            PhoneLookupHash = PhoneRules.TryNormalize(input.PhoneNumber, out var phone) ? hasher.CreatePhoneLookupHash(phone) : null
        };
        var details = new DefaulterCase
        {
            ProductName = input.ProductName.Trim(), ProductCategory = input.ProductCategory.Trim(), InvoiceReference = input.InvoiceReference.Trim(),
            PurchaseDate = input.PurchaseDate!.Value.Date, OriginalAmount = input.OriginalAmount!.Value,
            ContactAttempts = input.ContactAttempts.Trim(), Description = input.Description.Trim()
        };
        return (person, details);
    }

    private string TryDecrypt(string encrypted)
    {
        try { return CnicRules.Format(protector.Decrypt(encrypted)); }
        catch (CryptographicException) { return "Unavailable (encryption key not found)"; }
    }
}
