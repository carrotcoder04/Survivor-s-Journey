using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Preserves existing serialized scenes while forwarding dedicated startup to DedicatedServerBootstrap.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public sealed class DedicatedServerLauncher : MonoBehaviour
    {
        private void Awake()
        {
            if (!DedicatedServerLaunchOptions.IsDedicatedServerProcess)
            {
                enabled = false;
                return;
            }

            DedicatedServerPresentationController.EnsureOn(gameObject);
            if (GetComponent<DedicatedServerBootstrap>() == null)
                gameObject.AddComponent<DedicatedServerBootstrap>();

            enabled = false;
        }
    }
}
