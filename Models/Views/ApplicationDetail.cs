namespace DefaulterDetectionSystem.Models;

public sealed class ApplicationDetail
{
    public Guid Id { get; set; }
    public string BusinessName { get; set; } = string.Empty;
    public string RegistrationNumber { get; set; } = string.Empty;
    public string BusinessEmail { get; set; } = string.Empty;
    public string BusinessPhone { get; set; } = string.Empty;
    public string BusinessAddress { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string RepresentativeName { get; set; } = string.Empty;
    public string EncryptedRepresentativeCnic { get; set; } = string.Empty;
    /// <summary>Filled by the service for roles allowed to see it.</summary>
    public string RepresentativeCnic { get; set; } = string.Empty;
    public string RepresentativeEmail { get; set; } = string.Empty;
    public string RepresentativePhone { get; set; } = string.Empty;
    public ReviewStatus BusinessReviewStatus { get; set; }
    public ReviewStatus RepresentativeReviewStatus { get; set; }
    public DateTime CreatedDate { get; set; }
    public List<DocumentInfo> Documents { get; set; } = [];
    public List<ReviewInfo> Reviews { get; set; } = [];
}

public sealed class DocumentInfo
{
    public Guid Id { get; set; }
    public string FileName { get; set; } = string.Empty;
    public long Size { get; set; }
}

public sealed class ReviewInfo
{
    public string ReviewType { get; set; } = string.Empty;
    public ReviewStatus Decision { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string ReviewedBy { get; set; } = string.Empty;
    public DateTime ReviewedDate { get; set; }
}

public sealed class ReviewResult
{
    public bool Reviewed { get; set; }
    /// <summary>Set when the final approval created the business and its first invitation.</summary>
    public InvitationDeliveryTarget? Invitation { get; set; }
}

public enum ReviewOutcome { Reviewed, Unchanged, InvitationSent, InvitationEmailFailed }
