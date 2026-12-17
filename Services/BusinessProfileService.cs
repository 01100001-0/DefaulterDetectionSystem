using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;

namespace DefaulterDetectionSystem.Services;

/// <summary>Business users view their business; only the BusinessPrimeAdmin edits its contact details.</summary>
public sealed class BusinessProfileService(IUserRepository repository)
{
    public Task<BusinessProfile?> GetAsync(Actor actor, CancellationToken cancellationToken = default)
    {
        RoleGuard.RequireBusinessUser(actor);
        return repository.GetBusinessProfileAsync(actor.UserId, cancellationToken);
    }

    public Task<bool> UpdateAsync(Actor actor, BusinessProfileInput input, CancellationToken cancellationToken = default)
    {
        RoleGuard.RequireBusinessUser(actor);
        if (actor.Role != ProjectRoles.BusinessPrimeAdmin) throw new UnauthorizedAccessException("Only the business administrator can edit the profile.");
        ArgumentNullException.ThrowIfNull(input);
        var errors = TextRules.Collect(
            EmailRules.IsValid(input.Email) ? null : "A valid email is required.",
            PhoneRules.Check(input.Phone),
            TextRules.Check(input.Address, "Address", FieldLimits.Address),
            TextRules.Check(input.City, "City", FieldLimits.City));
        if (errors.Count > 0) throw new ArgumentException(string.Join(" ", errors), nameof(input));
        input.Phone = PhoneRules.Format(input.Phone);
        return repository.UpdateBusinessProfileAsync(actor.UserId, input, cancellationToken);
    }
}
