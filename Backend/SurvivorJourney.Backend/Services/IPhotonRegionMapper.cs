namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Maps a hosting-provider region to the Photon region that owns the Fusion session.
/// </summary>
public interface IPhotonRegionMapper
{
    bool TryMap(string hostingRegion, out string photonRegion);
}
