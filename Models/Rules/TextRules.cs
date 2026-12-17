using System.Text.RegularExpressions;

namespace DefaulterDetectionSystem.Models;

/// <summary>
/// One check for every free-text field: required, length, no hidden control characters, no HTML or script tags.
/// Razor already encodes everything it prints, so this is a second lock that also keeps the stored data clean.
/// </summary>
public static partial class TextRules
{
    /// <summary>Returns a message for the user, or null when the text is fine.</summary>
    public static string? Check(string? value, string label, int maximumLength, bool required = true)
    {
        if (string.IsNullOrWhiteSpace(value)) return required ? $"{label} is required." : null;
        if (value.Trim().Length > maximumLength) return $"{label} can be up to {maximumLength} characters.";
        if (value.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t'))) return $"{label} contains characters that are not allowed.";
        return Tag().IsMatch(value) ? $"{label} cannot contain HTML or script tags." : null;
    }

    /// <summary>The messages of every failed check, in order.</summary>
    public static List<string> Collect(params string?[] results) => results.OfType<string>().ToList();

    /// <summary>For single values: throws the message as an ArgumentException.</summary>
    public static void Require(string? value, string label, int maximumLength, bool required = true)
    {
        if (Check(value, label, maximumLength, required) is { } error) throw new ArgumentException(error);
    }

    // "<b", "</a", "<!--", "<?xml" — but not "a < b" or "paid <5000".
    [GeneratedRegex(@"<[a-zA-Z/!?]")]
    private static partial Regex Tag();
}
