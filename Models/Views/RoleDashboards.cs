namespace DefaulterDetectionSystem.Models;

/// <summary>Verifier dashboard: the verifier's queue and their own decisions.</summary>
public sealed class ReviewerSummary
{
    public int Pending { get; set; }
    public DateTime? OldestPending { get; set; }
    public int Approved { get; set; }
    public int Rejected { get; set; }
    public int LastSevenDays { get; set; }
    public List<RecentDecision> Recent { get; set; } = [];
}

public sealed class RecentDecision
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public ReviewStatus Decision { get; set; }
    public DateTime ReviewedDate { get; set; }
}

/// <summary>Support dashboard: invitation and email health, and accounts that may need help.</summary>
public sealed class SupportSummary
{
    public int PendingInvitations { get; set; }
    public int ExpiredInvitations { get; set; }
    public int UsedInvitations { get; set; }
    public int RevokedInvitations { get; set; }
    public int SentEmails { get; set; }
    public int FailedEmails { get; set; }
    public int PendingEmails { get; set; }
    public int LockedAccounts { get; set; }
    public int InactiveAccounts { get; set; }
}

public sealed class BusinessProfile
{
    public Guid Id { get; set; }
    public string BusinessName { get; set; } = string.Empty;
    public string RegistrationNumber { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public DateTime CreatedDate { get; set; }
    public int ActiveMembers { get; set; }
    public int TotalCases { get; set; }
}
