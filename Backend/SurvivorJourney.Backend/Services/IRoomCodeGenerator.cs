namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Generates player-facing six-digit room codes.
/// </summary>
public interface IRoomCodeGenerator
{
    string Generate();
}
