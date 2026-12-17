using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;

namespace DefaulterDetectionSystem.Services;

/// <summary>
/// Anyone can check a CNIC or phone number. Only verified (approved) cases are returned, names are masked and no
/// business, invoice, evidence or contact detail is exposed. Cleared records stay visible with their status.
/// </summary>
public sealed class PublicLookupService(ICaseRepository repository, ICnicLookupHasher hasher)
{
    public async Task<PublicLookupResult> LookupAsync(string? kind, string? value, CancellationToken cancellationToken = default)
    {
        string hash;
        if (kind == "cnic")
        {
            if (!CnicRules.TryNormalize(value, out var cnic)) throw new ArgumentException(CnicRules.Check(value));
            hash = hasher.CreateLookupHash(cnic);
        }
        else if (kind == "phone")
        {
            if (!PhoneRules.TryNormalize(value, out var phone)) throw new ArgumentException(PhoneRules.Check(value));
            hash = hasher.CreatePhoneLookupHash(phone);
        }
        else throw new ArgumentException("Choose CNIC or phone.");

        var records = await repository.PublicLookupAsync(kind, hash, cancellationToken);
        foreach (var record in records) record.PersonName = NameMasking.Mask(record.PersonName);
        return new PublicLookupResult { Kind = kind, Records = records.OrderByDescending(r => r.PurchaseDate).ToList() };
    }
}
