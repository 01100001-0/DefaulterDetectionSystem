namespace DefaulterDetectionSystem.Models;

public sealed class AdminOverview
{
    /// <summary>Applications waiting for the BusinessVerifier's decision.</summary>
    public int PendingApplicationReviews { get; set; }
    /// <summary>Applications waiting more than 72 hours at either stage.</summary>
    public int StaleApplications { get; set; }
    public int RejectedApplications { get; set; }
    public int PendingCaseReviews { get; set; }
    public int ApprovedCases { get; set; }
    public int RejectedCases { get; set; }
    public int ApprovedApplications { get; set; }
    public int TotalApplications => PendingApplicationReviews + ApprovedApplications + RejectedApplications;
    public int TotalCases => PendingCaseReviews + ApprovedCases + RejectedCases;
    public int ApprovedBusinesses { get; set; }
    public int ActiveUsers { get; set; }
    public int OpenInvitations { get; set; }
    public int ExpiredInvitations { get; set; }
    public int FailedEmails { get; set; }
    public List<RoleCount> StaffByRole { get; set; } = [];

    /// <summary>Internal roles with no active account: their part of the workflow cannot progress.</summary>
    public IEnumerable<string> UnstaffedRoles => StaffByRole.Where(r => r.Active == 0).Select(r => r.Role);
}

public sealed class RoleCount
{
    public string Role { get; set; } = string.Empty;
    public int Active { get; set; }
}
