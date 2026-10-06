namespace SurvivorJourney.Backend.Configuration;

/// <summary>
/// Holds non-secret identifiers required by the PlayFab MPS API.
/// </summary>
public sealed class PlayFabOptions
{
    public const string SectionName = "PlayFab";

    public string TitleId { get; init; } = string.Empty;
    public string BuildId { get; init; } = string.Empty;
}
