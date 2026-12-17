namespace DefaulterDetectionSystem.Models;

/// <summary>
/// What a business may still change on an APPROVED case: how to reach the person and the story.
/// Who the person is, what was bought and how much is owed stay locked, because a verifier approved exactly those facts.
/// </summary>
public sealed class CaseDetailsInput
{
    public Guid CaseId { get; set; }
    /// <summary>From the country list next to the number; empty when PhoneNumber already has a code.</summary>
    public string? PhoneCountry { get; set; }
    public string? PhoneNumber { get; set; }
    public string? CompleteAddress { get; set; }
    public string ContactAttempts { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public long? Version { get; set; }
}
