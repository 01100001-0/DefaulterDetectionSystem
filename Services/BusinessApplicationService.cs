using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;

namespace DefaulterDetectionSystem.Services;

public sealed class BusinessApplicationService(IBusinessApplicationRepository repository, ICnicProtector protector, ICnicLookupHasher hasher)
{
    /// <summary>Validates and saves a public application as Pending together with its proof documents.</summary>
    public async Task<Guid> SubmitAsync(BusinessApplicationInput input, IReadOnlyList<FileUpload> documents, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = Validate(input, documents);
        if (errors.Count != 0) throw new ArgumentException(string.Join(" ", errors), nameof(input));

        CnicRules.TryNormalize(input.RepresentativeCnic, out var cnic);
        var application = new BusinessRegistrationApplication
        {
            Id = Guid.NewGuid(),
            BusinessName = input.BusinessName.Trim(), RegistrationNumber = input.RegistrationNumber.Trim(),
            BusinessEmail = input.BusinessEmail.Trim(), BusinessPhone = PhoneRules.Format(input.BusinessPhone),
            BusinessAddress = input.BusinessAddress.Trim(), City = input.City.Trim(),
            RepresentativeName = input.RepresentativeName.Trim(),
            EncryptedRepresentativeCnic = protector.Encrypt(cnic), RepresentativeCnicLookupHash = hasher.CreateLookupHash(cnic),
            RepresentativeEmail = input.RepresentativeEmail.Trim(), RepresentativePhone = PhoneRules.Format(input.RepresentativePhone)
        };
        return await repository.AddPendingAsync(application, documents, cancellationToken)
            ?? throw new ArgumentException("This registration number is already registered or waiting for review.", nameof(input));
    }

    public static IReadOnlyList<string> Validate(BusinessApplicationInput input, IReadOnlyList<FileUpload>? documents = null)
    {
        var errors = ValidateBusiness(input).Concat(ValidateRepresentative(input)).ToList();
        if (documents is not null) errors.AddRange(EvidenceRules.Validate(documents, required: true));
        return errors;
    }

    /// <summary>Step 1 of the form: the business itself.</summary>
    public static List<string> ValidateBusiness(BusinessApplicationInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return TextRules.Collect(
            TextRules.Check(input.BusinessName, "Business name", FieldLimits.BusinessName),
            TextRules.Check(input.RegistrationNumber, "Registration number", FieldLimits.Registration),
            EmailRules.IsValid(input.BusinessEmail) ? null : "A valid business email is required.",
            CheckPhone(input.BusinessPhone, "Business phone"),
            TextRules.Check(input.BusinessAddress, "Business address", FieldLimits.Address),
            TextRules.Check(input.City, "City", FieldLimits.City));
    }

    /// <summary>Step 2 of the form: the person authorized to represent the business.</summary>
    public static List<string> ValidateRepresentative(BusinessApplicationInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return TextRules.Collect(
            TextRules.Check(input.RepresentativeName, "Representative name", FieldLimits.PersonName),
            CnicRules.Check(input.RepresentativeCnic),
            EmailRules.IsValid(input.RepresentativeEmail) ? null : "A valid representative email is required.",
            CheckPhone(input.RepresentativePhone, "Representative phone"));
    }

    private static string? CheckPhone(string? value, string label) =>
        PhoneRules.Check(value) is { } problem ? $"{label}: {problem}" : null;
}
