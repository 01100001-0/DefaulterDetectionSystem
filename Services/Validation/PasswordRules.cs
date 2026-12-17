namespace DefaulterDetectionSystem.Services;

/// <summary>Rules for a NEW password. Signing in never applies them, so older passwords keep working.</summary>
public static class PasswordRules
{
    public const int MinimumLength = 8;
    public const int MaximumLength = 128;
    public const string Description = "8 to 128 characters with at least one letter, one number and one special character";

    /// <summary>The same rule for the browser, so people see it before sending the form.</summary>
    public const string HtmlPattern = @"(?=.*[A-Za-z])(?=.*[0-9])(?=.*[^A-Za-z0-9]).{8,128}";

    // Passwords that pass the character rules but are the first ones attackers try (compared without symbols at the end).
    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "password1", "password12", "password123", "p@ssw0rd", "p@ssword", "p@ssword1", "p@ssword123", "passw0rd", "pakistan1",
        "pakistan123", "qwerty123", "qwerty1234", "admin123", "admin1234", "abc12345", "abcd1234", "welcome1", "welcome123", "iloveyou1", "test1234", "a1234567"
    };

    public static void Validate(string password, string confirmPassword)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length is < MinimumLength or > MaximumLength ||
            !password.Any(char.IsLetter) || !password.Any(char.IsDigit) || password.All(char.IsLetterOrDigit))
            throw new ArgumentException($"Password must have {Description}.", nameof(password));
        if (Common.Contains(password) || Common.Contains(password.TrimEnd('!', '@', '#', '$', '%', '*', '.', '?')))
            throw new ArgumentException("This password is too common. Choose a different one.", nameof(password));
        if (!string.Equals(password, confirmPassword, StringComparison.Ordinal))
            throw new ArgumentException("Passwords do not match.", nameof(confirmPassword));
    }
}
