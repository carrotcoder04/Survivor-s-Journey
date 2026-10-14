using Cinemachine;
using Gameplay;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Points the gameplay camera at the local (input-authority) player. The Multiplayer scene uses a
    /// Cinemachine virtual camera when present; otherwise the CameraFollow component on the camera.
    /// </summary>
    public static class LocalPlayerCamera
    {
        public static void Follow(Transform target)
        {
            if (target == null)
                return;

            CinemachineVirtualCamera virtualCamera = Object.FindFirstObjectByType<CinemachineVirtualCamera>();
            if (virtualCamera != null)
            {
                virtualCamera.Follow = target;
                return;
            }

            CameraFollow follow = Object.FindFirstObjectByType<CameraFollow>();
            if (follow != null)
                follow.SetTarget(target);
        }
    }
}
