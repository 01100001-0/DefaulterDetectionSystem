namespace DefaulterDetectionSystem.Models;

public sealed class BusinessRegistrationApplication : BaseEntity
{
    public string BusinessName { get; set; } = string.Empty;
    public string RegistrationNumber { get; set; } = string.Empty;
    public string BusinessEmail { get; set; } = string.Empty;
    public string BusinessPhone { get; set; } = string.Empty;
    public string BusinessAddress { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string RepresentativeName { get; set; } = string.Empty;
    public string EncryptedRepresentativeCnic { get; set; } = string.Empty;
    public string RepresentativeCnicLookupHash { get; set; } = string.Empty;
    public string RepresentativeEmail { get; set; } = string.Empty;
    public string RepresentativePhone { get; set; } = string.Empty;
    public ReviewStatus BusinessReviewStatus { get; set; } = ReviewStatus.Pending;
    public ReviewStatus RepresentativeReviewStatus { get; set; } = ReviewStatus.Pending;
}
