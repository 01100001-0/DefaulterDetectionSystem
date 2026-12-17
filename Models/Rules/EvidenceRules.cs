namespace DefaulterDetectionSystem.Models;

/// <summary>Upload rules shared by business-application proof and case evidence.</summary>
public static class EvidenceRules
{
    public const int MaximumFiles = 3;
    public const long MaximumBytesPerFile = 2 * 1024 * 1024;
    public const string AcceptAttribute = ".pdf,.jpg,.png";
    private static readonly string[] Extensions = [".pdf", ".jpg", ".png"];

    public static bool IsAllowed(string? fileName, long size) =>
        !string.IsNullOrWhiteSpace(fileName) && size > 0 && size <= MaximumBytesPerFile &&
        Extensions.Contains(Path.GetExtension(fileName), StringComparer.OrdinalIgnoreCase);

    public static bool IsAllowedCount(int count) => count is >= 0 and <= MaximumFiles;

    public static string ContentTypeFor(string fileName) => Path.GetExtension(fileName).ToLowerInvariant() switch
    {
        ".pdf" => "application/pdf",
        ".jpg" => "image/jpeg",
        ".png" => "image/png",
        _ => throw new ArgumentException("Unsupported file type.", nameof(fileName))
    };

    /// <summary>Checks the file's first bytes so a renamed file cannot pass as a PDF or image.</summary>
    public static bool HasExpectedSignature(FileUpload file)
    {
        var content = file.Content.AsSpan();
        return Path.GetExtension(file.FileName).ToLowerInvariant() switch
        {
            ".pdf" => content.StartsWith("%PDF-"u8),
            ".jpg" => content.StartsWith(new byte[] { 0xff, 0xd8, 0xff }),
            ".png" => content.StartsWith(new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a }),
            _ => false
        };
    }

    /// <summary>Returns user-facing errors for a set of uploads.</summary>
    public static List<string> Validate(IReadOnlyList<FileUpload>? files, bool required)
    {
        var errors = new List<string>();
        var count = files?.Count ?? 0;
        if (required && count == 0) errors.Add("At least one supporting document is required.");
        if (!IsAllowedCount(count)) errors.Add($"A maximum of {MaximumFiles} files is allowed.");
        else if (files is not null && files.Any(f => f is null || !IsAllowed(f.FileName, f.Content.LongLength)))
            errors.Add("Files must be PDF, JPG, or PNG and no larger than 2 MB each.");
        else if (files is not null && files.Any(f => TextRules.Check(f.FileName, "File name", FieldLimits.FileName) is not null))
            errors.Add($"File names can be up to {FieldLimits.FileName} characters, without special symbols.");
        else if (files is not null && files.Any(f => !HasExpectedSignature(f)))
            errors.Add("A file's content does not match its extension.");
        return errors;
    }
}
