namespace DefaulterDetectionSystem.Models;

public sealed class AdminRecord
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public string Reference { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public List<AdminField> Fields { get; set; } = [];
}

public sealed class AdminField
{
    public string Label { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}


