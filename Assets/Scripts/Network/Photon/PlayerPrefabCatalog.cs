using System.Collections.Generic;
using Fusion;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Prefab nhân vật theo hệ, dùng chung cho mọi scene có GamePlayerSpawner.
    /// Kéo prefab vào là đủ: prefab nào thiếu PlayerServerStats sẽ được tự thêm trong Editor.
    /// </summary>
    [CreateAssetMenu(fileName = "PlayerPrefabCatalog", menuName = "Game Data/Player Prefab Catalog")]
    public sealed class PlayerPrefabCatalog : ScriptableObject
    {
        public const int ClassCount = 4;

        [Tooltip("Dùng khi hệ đó chưa có prefab trong Class Prefabs.")]
        [SerializeField] private NetworkObject defaultPrefab;

        [Tooltip("Index = Data.Models.CharacterClass: 0 Pháp sư (Mage), 1 Xạ thủ (Marksman), 2 Đấu sĩ (Fighter), 3 Đỡ đòn (Tank). Ô trống dùng Default Prefab.")]
        [SerializeField] private NetworkObject[] classPrefabs = new NetworkObject[ClassCount];

        /// <summary>Prefab của hệ, hoặc Default Prefab khi hệ đó để trống.</summary>
        public NetworkObject Get(byte characterClass)
        {
            if (classPrefabs != null && characterClass < classPrefabs.Length && classPrefabs[characterClass] != null)
                return classPrefabs[characterClass];

            return defaultPrefab;
        }

        public bool Validate(out string error)
        {
            if (defaultPrefab == null)
            {
                error = $"{name}: Default Prefab is not assigned.";
                return false;
            }

            foreach (NetworkObject prefab in All())
            {
                if (prefab.GetComponent<PlayerServerStats>() == null)
                    Debug.LogWarning($"[SPAWN] {prefab.name} has no PlayerServerStats; backend stats will not be applied.", prefab);
            }

            error = string.Empty;
            return true;
        }

        private IEnumerable<NetworkObject> All()
        {
            if (defaultPrefab != null)
                yield return defaultPrefab;

            if (classPrefabs == null)
                yield break;

            foreach (NetworkObject prefab in classPrefabs)
            {
                if (prefab != null)
                    yield return prefab;
            }
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            if (classPrefabs == null || classPrefabs.Length != ClassCount)
                System.Array.Resize(ref classPrefabs, ClassCount);

            if (Application.isPlaying)
                return;

            // Sửa prefab asset sau khi Inspector xử lý xong.
            var prefabs = new List<NetworkObject>(All());
            UnityEditor.EditorApplication.delayCall += () => EnsurePlayerServerStats(prefabs);
        }

        private static void EnsurePlayerServerStats(List<NetworkObject> prefabs)
        {
            foreach (NetworkObject prefab in prefabs)
            {
                if (prefab == null
                    || !UnityEditor.PrefabUtility.IsPartOfPrefabAsset(prefab)
                    || prefab.GetComponent<PlayerServerStats>() != null)
                    continue;

                string path = UnityEditor.AssetDatabase.GetAssetPath(prefab);
                GameObject root = UnityEditor.PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (root.GetComponent<PlayerServerStats>() == null)
                        root.AddComponent<PlayerServerStats>();

                    UnityEditor.PrefabUtility.SaveAsPrefabAsset(root, path);
                    Debug.Log($"[SPAWN] Added PlayerServerStats to {path}.");
                }
                finally
                {
                    UnityEditor.PrefabUtility.UnloadPrefabContents(root);
                }
            }
        }
#endif
    }
}
