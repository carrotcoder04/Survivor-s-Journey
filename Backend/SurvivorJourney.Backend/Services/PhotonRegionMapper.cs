using Microsoft.Extensions.Options;
using SurvivorJourney.Backend.Configuration;

namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Resolves deployment-defined server-to-Photon region mappings without hard-coding them in room logic.
/// </summary>
public sealed class PhotonRegionMapper : IPhotonRegionMapper
{
    private readonly IReadOnlyDictionary<string, string> _mappings;

    public PhotonRegionMapper(IOptions<GameServerOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _mappings = new Dictionary<string, string>(
            options.Value.PhotonRegionByHostingRegion,
            StringComparer.OrdinalIgnoreCase);
    }

    public bool TryMap(string hostingRegion, out string photonRegion)
    {
        photonRegion = string.Empty;
        if (string.IsNullOrWhiteSpace(hostingRegion))
            return false;

        return _mappings.TryGetValue(hostingRegion.Trim(), out photonRegion!);
    }
}
