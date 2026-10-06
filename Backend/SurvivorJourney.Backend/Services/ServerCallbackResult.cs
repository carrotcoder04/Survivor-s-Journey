namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Describes the safe HTTP outcome for an authenticated dedicated server callback.
/// </summary>
public enum ServerCallbackResult
{
    Accepted,
    NotFound,
    Unauthorized,
    InvalidState
}
