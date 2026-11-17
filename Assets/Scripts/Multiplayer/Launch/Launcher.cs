using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Compatibility placeholder for scenes created before FusionLauncher.
    /// Session ownership now belongs to FusionLauncher.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public sealed class Launcher : MonoBehaviour
    {
    }
}
