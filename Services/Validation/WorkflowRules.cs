using DefaulterDetectionSystem.Models;
namespace DefaulterDetectionSystem.Services;

public static class WorkflowRules
{
    /// <summary>One BusinessVerifier decision covers the business and its representative.</summary>
    public static bool CanReviewApplication(string role, ReviewStatus businessStatus, ReviewStatus representativeStatus) =>
        role == ProjectRoles.BusinessVerifier && representativeStatus == ReviewStatus.Pending && businessStatus != ReviewStatus.Rejected;


    public static bool IsSearchVisible(ReviewStatus status) => status == ReviewStatus.Approved;

    public static bool CanEditCase(string role, Guid actorBusinessId, Guid caseBusinessId,
        Guid actorId, Guid submitterId, ReviewStatus status) =>
        actorBusinessId != Guid.Empty && actorBusinessId == caseBusinessId &&
        actorId != Guid.Empty && status == ReviewStatus.Pending &&
        (role == ProjectRoles.BusinessPrimeAdmin ||
         (role == ProjectRoles.BusinessEmployee && actorId == submitterId));
}
