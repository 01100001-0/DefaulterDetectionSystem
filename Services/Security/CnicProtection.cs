using System.Security.Cryptography;
using System.Text;
using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;

namespace DefaulterDetectionSystem.Services.Security;

public sealed class CnicProtector(IDataProtectionProvider provider) : ICnicProtector
{
    private readonly IDataProtector _protector = provider.CreateProtector("DefaulterDetection.Cnic.v1");

    public string Encrypt(string normalizedCnic)
    {
        if (!CnicRules.TryNormalize(normalizedCnic, out var value) || value != normalizedCnic)
            throw new ArgumentException("A normalized 13-digit CNIC is required.", nameof(normalizedCnic));
        return _protector.Protect(value);
    }

    public string Decrypt(string encryptedCnic) => _protector.Unprotect(encryptedCnic);
}

public sealed class CnicLookupHasher : ICnicLookupHasher
{
    private readonly byte[] _key;

    public CnicLookupHasher(IConfiguration configuration)
    {
        var encodedKey = configuration["CnicProtection:LookupKey"];
        if (string.IsNullOrWhiteSpace(encodedKey))
            throw new InvalidOperationException("CnicProtection:LookupKey must be configured as a base64-encoded secret of at least 32 bytes.");
        try { _key = Convert.FromBase64String(encodedKey); }
        catch (FormatException) { throw new InvalidOperationException("CnicProtection:LookupKey must be valid base64."); }
        if (_key.Length < 32) throw new InvalidOperationException("CnicProtection:LookupKey must contain at least 32 bytes.");
    }

    public string CreateLookupHash(string normalizedCnic)
    {
        if (!CnicRules.TryNormalize(normalizedCnic, out var value) || value != normalizedCnic)
            throw new ArgumentException("A normalized 13-digit CNIC is required.", nameof(normalizedCnic));
        return Convert.ToHexString(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(value)));
    }

    public string CreatePhoneLookupHash(string normalizedPhone)
    {
        if (!PhoneRules.TryNormalize(normalizedPhone, out var value) || value != normalizedPhone)
            throw new ArgumentException("A normalized phone number is required.", nameof(normalizedPhone));
        // Domain prefix keeps phone and CNIC hashes from ever colliding.
        return Convert.ToHexString(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes("phone:" + value)));
    }
}
