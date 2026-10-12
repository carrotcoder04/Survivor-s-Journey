using Gameplay;
using Network.Photon;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Network.Photon.Editor
{
    /// <summary>
    /// Serializes dedicated-server and client entry points into the existing Home scene.
    /// </summary>
    public static class DedicatedServerSceneSetup
    {
        private const string HomeScenePath = "Assets/Scenes/Home.unity";
        private const string NetworkRootName = "FusionNetworkRoot";

        [MenuItem("Tools/Fusion/Configure Dedicated Server Entry Points")]
        public static void Configure()
        {
            Scene scene = EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
            GameObject networkRoot = GameObject.Find(NetworkRootName);
            if (networkRoot == null)
                throw new System.InvalidOperationException($"Missing '{NetworkRootName}' in {HomeScenePath}.");

            FusionLauncher fusionLauncher = networkRoot.GetComponent<FusionLauncher>();
            if (fusionLauncher == null)
                throw new System.InvalidOperationException("FusionNetworkRoot is missing FusionLauncher.");

            ClientLauncher clientLauncher = GetOrAdd<ClientLauncher>(networkRoot);
            DedicatedServerBootstrap dedicatedServerBootstrap = GetOrAdd<DedicatedServerBootstrap>(networkRoot);
            RoomApiClient roomApiClient = GetOrAdd<RoomApiClient>(networkRoot);

            SetObjectReference(clientLauncher, "fusionLauncher", fusionLauncher);
            SetObjectReference(dedicatedServerBootstrap, "fusionLauncher", fusionLauncher);

            HomeController homeController = Object.FindObjectOfType<HomeController>();
            if (homeController == null)
                throw new System.InvalidOperationException("Home scene is missing HomeController.");

            SetObjectReference(homeController, "clientLauncher", clientLauncher);
            SetObjectReference(homeController, "roomApiClient", roomApiClient);

            EditorUtility.SetDirty(networkRoot);
            EditorUtility.SetDirty(homeController);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[SERVER] Dedicated server bootstrap, room API client, and client launcher configured in Home scene.", networkRoot);
        }

        private static T GetOrAdd<T>(GameObject target) where T : Component
        {
            T component = target.GetComponent<T>();
            return component != null ? component : target.AddComponent<T>();
        }

        private static void SetObjectReference(Object target, string propertyName, Object value)
        {
            SerializedObject serializedObject = new SerializedObject(target);
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            if (property == null)
                throw new System.InvalidOperationException($"Missing serialized property '{propertyName}' on {target.GetType().Name}.");

            property.objectReferenceValue = value;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
