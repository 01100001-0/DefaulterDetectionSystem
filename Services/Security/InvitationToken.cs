using System.Security.Cryptography;
using System.Text;
using DefaulterDetectionSystem.Models;
namespace DefaulterDetectionSystem.Services;

public sealed class InvitationToken
{
    public string Value { get; }
    public string Hash { get; }

    private InvitationToken(string value, string hash) { Value = value; Hash = hash; }

    public static InvitationToken Create()
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        return new InvitationToken(token, HashValue(token));
    }

    public static string HashValue(string token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }
}
