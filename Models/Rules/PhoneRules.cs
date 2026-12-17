using System.Text.RegularExpressions;

namespace DefaulterDetectionSystem.Models;

/// <summary>A country's calling code and how many digits follow it (without the leading 0 people write at home).</summary>
public sealed record PhoneCountry(string Code, string Iso, string Name, int MinimumDigits, int MaximumDigits, string Example);

public static partial class PhoneRules
{
    public const string HomeCode = "92";

    public static readonly IReadOnlyList<PhoneCountry> Countries =
    [
        new(HomeCode, "PK", "Pakistan", 9, 11, "300 1234567"),
        new("93", "AF", "Afghanistan", 9, 9, "70 123 4567"), new("61", "AU", "Australia", 9, 9, "412 345 678"), new("973", "BH", "Bahrain", 8, 8, "3600 1234"),
        new("880", "BD", "Bangladesh", 8, 10, "1812 345678"), new("86", "CN", "China", 10, 11, "131 2345 6789"), new("33", "FR", "France", 9, 9, "6 12 34 56 78"),
        new("49", "DE", "Germany", 7, 11, "1512 3456789"), new("91", "IN", "India", 10, 10, "81234 56789"), new("98", "IR", "Iran", 10, 10, "912 345 6789"),
        new("39", "IT", "Italy", 8, 11, "312 345 6789"), new("965", "KW", "Kuwait", 8, 8, "500 12345"), new("60", "MY", "Malaysia", 8, 10, "12 345 6789"),
        new("31", "NL", "Netherlands", 9, 9, "6 12345678"), new("47", "NO", "Norway", 8, 8, "406 12 345"), new("968", "OM", "Oman", 8, 8, "9212 3456"),
        new("974", "QA", "Qatar", 8, 8, "3312 3456"), new("966", "SA", "Saudi Arabia", 9, 9, "51 234 5678"), new("65", "SG", "Singapore", 8, 8, "8123 4567"),
        new("27", "ZA", "South Africa", 9, 9, "71 123 4567"), new("34", "ES", "Spain", 9, 9, "612 34 56 78"), new("90", "TR", "Turkey", 10, 10, "501 234 5678"),
        new("971", "AE", "United Arab Emirates", 8, 9, "50 123 4567"), new("44", "GB", "United Kingdom", 9, 10, "7400 123456"), new("1", "US", "United States / Canada", 10, 10, "201 555 0123")
    ];

    /// <summary>
    /// One spelling per number, so a search matches however it was typed:
    /// 0300-1234567, +92 300 1234567 and 0092 300 1234567 all become 03001234567. Other countries become +[code][number].
    /// </summary>
    public static bool TryNormalize(string? value, out string normalized)
    {
        normalized = string.Empty;
        if (Parse(value, out var country, out var number) is not null) return false;
        normalized = country.Code == HomeCode ? "0" + number : $"+{country.Code}{number}";
        return true;
    }

    /// <summary>Says exactly what is wrong, or null when the number is fine.</summary>
    public static string? Check(string? value) => Parse(value, out _, out _);

    /// <summary>Joins the country list and the number box. A number typed with its own +code wins over the list.</summary>
    public static string Combine(string? code, string? number)
    {
        var typed = number?.Trim() ?? "";
        return typed.Length == 0 || typed.StartsWith('+') || typed.StartsWith("00", StringComparison.Ordinal) ? typed : $"+{(string.IsNullOrWhiteSpace(code) ? HomeCode : code.Trim())} {typed}";
    }

    /// <summary>The reverse of Combine, for showing a saved number in the two boxes again.</summary>
    public static (string Code, string Number) Split(string? value) =>
        Parse(value, out var country, out var number) is null ? (country.Code, Spaced(country, number)) : (HomeCode, value?.Trim() ?? "");

    /// <summary>How numbers are saved and shown: +92 300 1234567.</summary>
    public static string Format(string? value) =>
        Parse(value, out var country, out var number) is null ? $"+{country.Code} {Spaced(country, number)}" : value?.Trim() ?? "";

    private static string Spaced(PhoneCountry country, string number) =>
        country.Code == HomeCode && number[0] == '3' ? $"{number[..3]} {number[3..]}" : number;

    private static string? Parse(string? value, out PhoneCountry country, out string number)
    {
        country = Countries[0];
        number = string.Empty;
        var typed = value?.Trim() ?? "";
        if (typed.Length == 0) return "Enter a phone number.";
        if (!Allowed().IsMatch(typed)) return "A phone number can contain only digits, spaces, dashes and a + at the start.";
        var digits = string.Concat(typed.Where(char.IsAsciiDigit));

        var international = typed.StartsWith('+');
        if (!international && digits.StartsWith("00", StringComparison.Ordinal)) { international = true; digits = digits[2..]; }
        if (!international && digits.Length == 12 && digits.StartsWith(HomeCode, StringComparison.Ordinal)) international = true;   // 923001234567
        if (international)
        {
            if (Countries.FirstOrDefault(c => digits.StartsWith(c.Code, StringComparison.Ordinal)) is not { } match) return "This country code is not supported. Choose a country from the list.";
            country = match;
            digits = digits[match.Code.Length..];
        }
        if (digits.StartsWith('0')) digits = digits[1..];   // the 0 people write at home is never part of the international number

        if (country.Code == HomeCode)
        {
            if (digits.StartsWith('3') ? digits.Length != 10 : !Landline().IsMatch(digits))
                return "Enter a Pakistani mobile with 11 digits, like 0300 1234567, or a landline with its city code, like 042 35761234.";
        }
        else if (digits.Length < country.MinimumDigits || digits.Length > country.MaximumDigits)
        {
            var length = country.MinimumDigits == country.MaximumDigits ? $"{country.MinimumDigits}" : $"{country.MinimumDigits} to {country.MaximumDigits}";
            return $"A number in {country.Name} has {length} digits after +{country.Code}, like {country.Example}.";
        }
        if (digits.Distinct().Count() == 1) return "This is not a valid phone number.";
        number = digits;
        return null;
    }

    [GeneratedRegex(@"^\+?[0-9 ()\-]+$")]
    private static partial Regex Allowed();

    // City code and number (9 or 10 digits), or a company number such as 042 111 000 111.
    [GeneratedRegex("^(?:[24-9][0-9]{8,9}|[24-9][0-9]111[0-9]{6})$")]
    private static partial Regex Landline();
}

public static class NameMasking
{
    /// <summary>"Ali Raza Khan" -> "Ali R*** K***": enough to recognise, not enough to identify a stranger.</summary>
    public static string Mask(string? fullName)
    {
        var parts = (fullName ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return "—";
        return string.Join(' ', parts.Select((p, i) => i == 0 ? p : p[..1].ToUpperInvariant() + "***"));
    }
}
