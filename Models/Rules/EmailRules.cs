using System.Net.Mail;

namespace DefaulterDetectionSystem.Models;

public static class EmailRules
{
    public const int MaximumLength = 254;

    public static bool IsValid(string? email)
    {
        var value = email?.Trim();
        return !string.IsNullOrEmpty(value) && value.Length <= MaximumLength &&
               MailAddress.TryCreate(value, out var address) &&
               string.Equals(address.Address, value, StringComparison.OrdinalIgnoreCase);
    }
}
