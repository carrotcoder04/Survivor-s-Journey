namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Creates and verifies per-allocation secrets used by dedicated server callback endpoints.
/// </summary>
public interface IServerCallbackTokenFactory
{
    string Create();
    string Hash(string token);
    bool Matches(string storedHash, string presentedToken);
}
