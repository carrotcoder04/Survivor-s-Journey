namespace SurvivorJourney.Backend.Models;

/// <summary>
/// Selects the implementation that supplies a dedicated game-server process.
/// </summary>
public enum GameServerHostingMode
{
    Local,
    PlayFab
}
