using DefaulterDetectionSystem.Models;

namespace DefaulterDetectionSystem.Interfaces;

public interface ICnicLookupHasher
{
    string CreateLookupHash(string normalizedCnic);
    /// <summary>Keyed hash of a normalized phone (see PhoneRules) for exact-match search.</summary>
    string CreatePhoneLookupHash(string normalizedPhone);
}
