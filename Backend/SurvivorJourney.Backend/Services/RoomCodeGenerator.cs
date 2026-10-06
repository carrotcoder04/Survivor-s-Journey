using System.Security.Cryptography;

namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Generates unpredictable six-digit room codes using a cryptographic random source.
/// </summary>
public sealed class RoomCodeGenerator : IRoomCodeGenerator
{
    public string Generate()
    {
        return RandomNumberGenerator.GetInt32(100_000, 1_000_000).ToString();
    }
}
