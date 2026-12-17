namespace DefaulterDetectionSystem.Models;

public sealed class CaseEvidence : BaseEntity
{
    public Guid CaseId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string FileType { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public byte[] FileBytes { get; set; } = [];
    public Guid UploadedByUserId { get; set; }
}
