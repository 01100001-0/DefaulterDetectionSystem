namespace DefaulterDetectionSystem.Models;

/// <summary>A downloadable file (application proof or case evidence).</summary>
public sealed class StoredFile
{
    public Guid Id { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public byte[] Bytes { get; set; } = [];
}
