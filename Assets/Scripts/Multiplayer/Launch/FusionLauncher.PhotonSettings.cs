using Fusion.Photon.Realtime;

namespace Network.Photon
{
    /// <summary>
    /// Creates per-session Photon settings so a backend-selected region never mutates global client settings.
    /// </summary>
    public sealed partial class FusionLauncher
    {
        private static FusionAppSettings CreatePhotonSettingsForRegion(string photonRegion)
        {
            if (string.IsNullOrWhiteSpace(photonRegion))
                return null;

            if (!PhotonAppSettings.TryGetGlobal(out PhotonAppSettings globalSettings)
                || globalSettings == null
                || globalSettings.AppSettings == null)
            {
                throw new System.InvalidOperationException("PhotonAppSettings is not configured for this project.");
            }

            FusionAppSettings sessionSettings = globalSettings.AppSettings.GetCopy();
            sessionSettings.FixedRegion = photonRegion.Trim();
            sessionSettings.BestRegionSummaryFromStorage = null;
            return sessionSettings;
        }
    }
}
