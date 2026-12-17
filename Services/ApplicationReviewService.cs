using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;

namespace DefaulterDetectionSystem.Services;

/// <summary>
/// Verification of a business application. The applicant is the representative, so one BusinessVerifier checks the
/// business details and the representative's authority together and makes one decision. Approval creates the
/// business and emails the representative a BusinessPrimeAdmin invitation.
/// </summary>
public sealed class ApplicationReviewService(IBusinessApplicationRepository repository, ICnicProtector protector, NotificationMailer mailer)
{
    public Task<PagedResult<BusinessApplicationQueueItem>> GetQueueAsync(Actor actor, int page = 1, CancellationToken cancellationToken = default)
    {
        RoleGuard.Require(actor, ProjectRoles.BusinessVerifier, ProjectRoles.PlatformAdmin);
        return repository.GetQueueAsync(actor.UserId, page, cancellationToken);
    }

    public async Task<ApplicationDetail?> GetDetailAsync(Actor actor, Guid applicationId, CancellationToken cancellationToken = default)
    {
        RoleGuard.Require(actor, ProjectRoles.BusinessVerifier, ProjectRoles.PlatformAdmin);
        var detail = await repository.GetDetailAsync(actor.UserId, applicationId, cancellationToken);
        // The verifier must see the representative's CNIC to verify their identity.
        if (detail is not null) detail.RepresentativeCnic = TryDecrypt(detail.EncryptedRepresentativeCnic);
        return detail;
    }

    public Task<StoredFile?> GetDocumentAsync(Actor actor, Guid documentId, CancellationToken cancellationToken = default)
    {
        RoleGuard.Require(actor, ProjectRoles.BusinessVerifier, ProjectRoles.PlatformAdmin);
        return repository.GetDocumentAsync(actor.UserId, documentId, cancellationToken);
    }

    public async Task<ReviewOutcome> ReviewAsync(Actor actor, Guid applicationId, ReviewStatus decision, string? reason, CancellationToken cancellationToken = default)
    {
        RoleGuard.Require(actor, ProjectRoles.BusinessVerifier);
        if (applicationId == Guid.Empty) throw new ArgumentException("Application ID is required.", nameof(applicationId));
        if (decision is not (ReviewStatus.Approved or ReviewStatus.Rejected)) throw new ArgumentException("Choose Approve or Reject.", nameof(decision));
        if (decision == ReviewStatus.Rejected && string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("A rejection reason is required.", nameof(reason));
        TextRules.Require(reason, "Reason", FieldLimits.Reason, required: false);

        var token = InvitationToken.Create();
        var result = await repository.ReviewAsync(actor.UserId, applicationId, decision, reason?.Trim() ?? "", token.Hash, cancellationToken);
        if (!result.Reviewed) return ReviewOutcome.Unchanged;
        if (result.Invitation is null) return ReviewOutcome.Reviewed;
        return await mailer.SendAsync(result.Invitation, token.Value, cancellationToken) ? ReviewOutcome.InvitationSent : ReviewOutcome.InvitationEmailFailed;
    }

    // Data encrypted under a different key ring (e.g. a restored database) must not break the page.
    private string TryDecrypt(string encrypted)
    {
        try { return CnicRules.Format(protector.Decrypt(encrypted)); }
        catch (System.Security.Cryptography.CryptographicException) { return "Unavailable (encryption key not found)"; }
    }
}
