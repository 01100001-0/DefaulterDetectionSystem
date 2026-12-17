namespace DefaulterDetectionSystem.Models;

public sealed class ProjectAuditLog : BaseEntity
{
    public string EntityName { get; set; } = string.Empty;
    public Guid EntityId { get; set; }
    public string ActionName { get; set; } = string.Empty;
    public Guid? PerformedByUserId { get; set; }
    public DateTime ActionDate { get; set; }
    public string Details { get; set; } = string.Empty;
}
