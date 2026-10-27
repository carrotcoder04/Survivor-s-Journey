using Fusion;
using FusionIntroShared;
using Network.Photon;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Network.Photon.Editor
{
    /// <summary>
    /// Repairs the Home scene's persistent Fusion service root so it cannot be spawned as a network object.
    /// </summary>
    public static class HomeFusionNetworkRootRepair
    {
        private const string HomeScenePath = "Assets/Scenes/Home.unity";
        private const string NetworkRootName = "FusionNetworkRoot";

        [MenuItem("Tools/Fusion/Repair Home Network Root")]
        public static void Repair()
        {
            EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);

            GameObject root = GameObject.Find(NetworkRootName);
            if (root == null)
                throw new System.InvalidOperationException($"Missing '{NetworkRootName}' in {HomeScenePath}.");

            NetworkRunner runner = root.GetComponent<NetworkRunner>();
            FusionLauncher launcher = root.GetComponent<FusionLauncher>();
            if (runner == null || launcher == null)
                throw new System.InvalidOperationException("FusionNetworkRoot must contain both NetworkRunner and FusionLauncher.");

            PlayerSpawner demoPlayerSpawner = root.GetComponent<PlayerSpawner>();
            if (demoPlayerSpawner != null)
                Object.DestroyImmediate(demoPlayerSpawner);

            NetworkObject networkObject = root.GetComponent<NetworkObject>();
            if (networkObject != null)
                Object.DestroyImmediate(networkObject);

            NetworkSceneManagerDefault sceneManager = root.GetComponent<NetworkSceneManagerDefault>();
            if (sceneManager == null)
                sceneManager = root.AddComponent<NetworkSceneManagerDefault>();

            SerializedObject launcherData = new SerializedObject(launcher);
            launcherData.FindProperty("runner").objectReferenceValue = runner;
            launcherData.FindProperty("sceneManager").objectReferenceValue = sceneManager;
            launcherData.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(root);
            EditorSceneManager.MarkSceneDirty(root.scene);
            EditorSceneManager.SaveScene(root.scene);
            Debug.Log("[Fusion] Repaired Home FusionNetworkRoot.", root);
        }
    }
}
