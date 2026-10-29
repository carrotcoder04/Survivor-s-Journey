using Fusion;
using UnityEditor;
using UnityEngine;

namespace Network.Photon.Editor
{
    /// <summary>
    /// Read-only validation entry point for the multiplayer scene.
    /// It deliberately does not create, delete, save, or overwrite assets.
    /// </summary>
    public static class MultiplayerSceneSetup
    {
        private const string PlayerPrefabPath = "Assets/Prefabs/Players/Player.prefab";

        [MenuItem("Tools/Multiplayer/Validate Active Scene (Read Only)")]
        public static void ValidateActiveScene()
        {
            bool isValid = true;
            FusionLauncher launcher = Object.FindObjectOfType<FusionLauncher>(true);
            if (launcher == null)
            {
                Debug.LogError("[Multiplayer Validation] Active scene has no FusionLauncher.");
                isValid = false;
            }

            GamePlayerSpawner spawner = Object.FindObjectOfType<GamePlayerSpawner>(true);
            if (spawner == null)
            {
                Debug.LogError("[Multiplayer Validation] Active scene has no GamePlayerSpawner.");
                isValid = false;
            }
            else if (!spawner.ValidateConfiguration(out string spawnerError))
            {
                Debug.LogError($"[Multiplayer Validation] {spawnerError}", spawner);
                isValid = false;
            }

            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            if (!ValidatePlayerPrefab(playerPrefab))
                isValid = false;

            if (isValid)
                Debug.Log("[Multiplayer Validation] Active scene and Player.prefab passed read-only validation.");
        }

        private static bool ValidatePlayerPrefab(GameObject playerPrefab)
        {
            if (playerPrefab == null)
            {
                Debug.LogError($"[Multiplayer Validation] Missing prefab: {PlayerPrefabPath}");
                return false;
            }

            NetworkObject networkObject = playerPrefab.GetComponent<NetworkObject>();
            if (networkObject == null)
            {
                Debug.LogError("[Multiplayer Validation] Player.prefab is missing NetworkObject.", playerPrefab);
                return false;
            }

            bool isValid = true;
            foreach (MonoBehaviour component in playerPrefab.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (component != null)
                    continue;

                Debug.LogError("[Multiplayer Validation] Player.prefab contains a missing script reference.", playerPrefab);
                isValid = false;
            }

            return isValid;
        }
    }
}
