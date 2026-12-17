namespace DefaulterDetectionSystem.Models;

public sealed class TeamView
{
    public Guid BusinessId { get; set; }
    public string BusinessName { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public List<AccountOverview> Members { get; set; } = [];
    public List<TeamInvitation> Invitations { get; set; } = [];
}

public sealed class TeamInvitation
{
    public Guid Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public InvitationStatus Status { get; set; }
    public DateTimeOffset ExpiryDate { get; set; }
    public DateTime CreatedDate { get; set; }
    public string? DeliveryStatus { get; set; }
}

public sealed class EmployeeInviteResult
{
    /// <summary>created, member (email already has an account) or pending (a live invitation exists).</summary>
    public string Result { get; set; } = string.Empty;
    public InvitationDeliveryTarget? Invitation { get; set; }
}

public enum InviteOutcome { Sent, EmailFailed, AlreadyMember, AlreadyInvited }
