using System.Security.Cryptography;
using System.Text;

namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Uses random tokens, SHA-256 storage hashes, and fixed-time comparison for server callbacks.
/// </summary>
public sealed class ServerCallbackTokenFactory : IServerCallbackTokenFactory
{
    public string Create()
    {
        byte[] bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public string Hash(string token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    public bool Matches(string storedHash, string presentedToken)
    {
        if (string.IsNullOrWhiteSpace(storedHash) || string.IsNullOrWhiteSpace(presentedToken))
            return false;

        byte[] expected = Convert.FromHexString(storedHash);
        byte[] actual = SHA256.HashData(Encoding.UTF8.GetBytes(presentedToken));
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }
}
