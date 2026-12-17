using DefaulterDetectionSystem.Models;

namespace DefaulterDetectionSystem.Tests;

[TestClass]
public sealed class LookupRulesTests
{
    [TestMethod]
    [DataRow("0300-1234567", "03001234567")]
    [DataRow("+92 300 1234567", "03001234567")]
    [DataRow("0092 300 1234567", "03001234567")]
    [DataRow("(042) 111-555-000", "042111555000")]
    public void Phone_normalizes_common_formats(string input, string expected)
    {
        Assert.IsTrue(PhoneRules.TryNormalize(input, out var normalized));
        Assert.AreEqual(expected, normalized);
    }

    [TestMethod]
    [DataRow(null)] [DataRow("")] [DataRow("12345")] [DataRow("0300-12345AB")] [DataRow("030012345678901")]
    [DataRow("0300 123456")] [DataRow("+92 300 12345678")] [DataRow("+999 1234567")] [DataRow("+971 1")] [DataRow("3+001234567")] [DataRow("0333 3333333")]
    public void Phone_rejects_invalid_values(string? input) => Assert.IsFalse(PhoneRules.TryNormalize(input, out _));

    [TestMethod]
    [DataRow("971", "50 123 4567", "+971501234567", "+971 501234567")]
    [DataRow("971", "050 123 4567", "+971501234567", "+971 501234567")]
    [DataRow("92", "300 1234567", "03001234567", "+92 300 1234567")]
    [DataRow("92", "0300-1234567", "03001234567", "+92 300 1234567")]
    [DataRow("92", "+44 7400 123456", "+447400123456", "+44 7400123456")]
    [DataRow("1", "201 555 0123", "+12015550123", "+1 2015550123")]
    public void Country_code_and_number_are_joined_checked_and_split_again(string code, string number, string normalized, string shown)
    {
        var joined = PhoneRules.Combine(code, number);
        Assert.IsNull(PhoneRules.Check(joined));
        Assert.IsTrue(PhoneRules.TryNormalize(joined, out var value));
        Assert.AreEqual(normalized, value);
        Assert.AreEqual(shown, PhoneRules.Format(joined));
        var (splitCode, splitNumber) = PhoneRules.Split(shown);
        Assert.IsTrue(PhoneRules.TryNormalize(PhoneRules.Combine(splitCode, splitNumber), out var again));
        Assert.AreEqual(normalized, again);
        Assert.IsTrue(PhoneRules.TryNormalize(value, out var same) && same == value, "A normalized number stays the same.");
    }

    [TestMethod]
    public void Every_country_example_passes_its_own_rule()
    {
        foreach (var country in PhoneRules.Countries) Assert.IsNull(PhoneRules.Check(PhoneRules.Combine(country.Code, country.Example)), country.Name);
    }

    [TestMethod]
    [DataRow("3740516295634", null)] [DataRow("37405-1629563-4", null)]
    [DataRow("37405-162956", "You entered 11")] [DataRow("97405-1629563-4", "province")] [DataRow("07405-1629563-4", "province")]
    [DataRow("1111111111111", "same")] [DataRow("37405-16295A3-4", "only digits")] [DataRow("", "Enter a CNIC")]
    public void Cnic_errors_say_what_is_wrong(string value, string? expected)
    {
        var message = CnicRules.Check(value);
        if (expected is null) Assert.IsNull(message); else Assert.Contains(expected, message!);
    }

    [TestMethod]
    [DataRow("Ali Raza Khan", "Ali R*** K***")]
    [DataRow("Sara", "Sara")]
    [DataRow("  usman   tariq ", "usman T***")]
    [DataRow("", "—")]
    public void Names_are_masked_after_the_first_name(string input, string expected) => Assert.AreEqual(expected, NameMasking.Mask(input));
}
