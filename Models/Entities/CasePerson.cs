namespace DefaulterDetectionSystem.Models;

public sealed class CasePerson : BaseEntity
{
    public string FullName { get; set; } = string.Empty;
    public string EncryptedCnic { get; set; } = string.Empty;
    public string CnicLookupHash { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string? CompleteAddress { get; set; }
    public string? PhoneLookupHash { get; set; }
}
