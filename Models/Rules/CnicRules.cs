namespace DefaulterDetectionSystem.Models;

public static class CnicRules
{
    public const string Example = "35202-1234567-1";

    /// <summary>The same rule for the browser. The first digit is the province: 1 KP, 2 ex-FATA, 3 Punjab, 4 Sindh, 5 Balochistan, 6 Islamabad, 7 Gilgit-Baltistan, 8 AJK.</summary>
    public const string HtmlPattern = "[1-8][0-9]{4}-?[0-9]{7}-?[0-9]";

    public static bool TryNormalize(string? value, out string normalized) => Parse(value, out normalized) is null;

    /// <summary>Says exactly what is wrong, or null when the CNIC is fine.</summary>
    public static string? Check(string? value) => Parse(value, out _);

    /// <summary>12345-1234567-1 display format for a normalized 13-digit CNIC.</summary>
    public static string Format(string normalized) =>
        normalized.Length == 13 ? $"{normalized[..5]}-{normalized[5..12]}-{normalized[12]}" : normalized;

    private static string? Parse(string? value, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(value)) return $"Enter a CNIC, for example {Example}.";
        if (value.Any(c => !char.IsAsciiDigit(c) && c != '-' && !char.IsWhiteSpace(c))) return "A CNIC can contain only digits and dashes.";
        var digits = string.Concat(value.Where(char.IsAsciiDigit));
        if (digits.Length != 13) return $"A CNIC has exactly 13 digits. You entered {digits.Length}.";
        if (digits[0] is '0' or '9') return "This is not a valid CNIC. The first digit is the province code, 1 to 8.";
        if (digits.Distinct().Count() == 1) return "This is not a valid CNIC. All digits are the same.";
        normalized = digits;
        return null;
    }
}
