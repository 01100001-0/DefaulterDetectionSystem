using System.ComponentModel.DataAnnotations;

namespace DefaulterDetectionSystem.Models;

/// <summary>Contact details a BusinessPrimeAdmin may change. Name and registration number were verified and stay fixed.</summary>
public sealed class BusinessProfileInput
{
    [Required, EmailAddress, StringLength(EmailRules.MaximumLength)] public string Email { get; set; } = string.Empty;
    /// <summary>From the country list next to the number; empty when Phone already has a code.</summary>
    public string? PhoneCountry { get; set; }
    [Required, StringLength(40)] public string Phone { get; set; } = string.Empty;
    [Required, StringLength(300)] public string Address { get; set; } = string.Empty;
    [Required, StringLength(100)] public string City { get; set; } = string.Empty;
}
