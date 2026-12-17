namespace DefaulterDetectionSystem.Models;

public sealed class FileUpload
{
    public string FileName { get; set; } = string.Empty;
    public byte[] Content { get; set; } = [];
}
