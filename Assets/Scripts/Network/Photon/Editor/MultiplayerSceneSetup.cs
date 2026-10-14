using System.Linq;
using Fusion;
using Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Network.Photon.Editor
{
    /// <summary>
    /// Menu: Tools > Multiplayer > Setup Scene (2D)
    /// Tạo Player prefab 2D, Launcher, chỉnh Camera sang 2D và thêm scene vào Build Settings.
    /// </summary>
    public static class MultiplayerSceneSetup
    {
        private const string PrefabFolder = "Assets/Prefabs";
        private const string PlayerPrefabPath = PrefabFolder + "/Player.prefab";

        [MenuItem("Tools/Multiplayer/Setup Scene (2D)")]
        public static void Setup()
        {
            var playerPrefab = CreatePlayerPrefab();

            // Launcher
            var launcher = Object.FindObjectOfType<Launcher>();
            if (launcher == null)
                launcher = new GameObject("Launcher").AddComponent<Launcher>();

            var so = new SerializedObject(launcher);
            so.FindProperty("playerPrefab").objectReferenceValue = playerPrefab;
            so.ApplyModifiedProperties();

            // Xoá mặt đất 3D cũ (nếu có)
            var oldGround = GameObject.Find("Ground");
            if (oldGround != null) Object.DestroyImmediate(oldGround);

            SetupCamera2D();

            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AddSceneToBuildSettings(scene.path);

            Selection.activeObject = launcher.gameObject;
            Debug.Log("[Setup] Xong! Nhấn Play để test.");
        }

        private static NetworkObject CreatePlayerPrefab()
        {
            if (!AssetDatabase.IsValidFolder(PrefabFolder))
                AssetDatabase.CreateFolder("Assets", "Prefabs");

            // Luôn tạo lại để thay thế prefab 3D cũ
            var go = new GameObject("Player");
            var visuals = new GameObject("Visuals");
            visuals.transform.SetParent(go.transform, false);

            var spriteObject = new GameObject("Sprite");
            spriteObject.transform.SetParent(visuals.transform, false);
            var sprite = spriteObject.AddComponent<SpriteRenderer>();
            sprite.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd"); // hình tròn có sẵn
            go.transform.localScale = Vector3.one * 3f;

            var netObj = go.AddComponent<NetworkObject>();
            // Người chơi thoát -> Player của họ tự biến mất trên máy người khác
            netObj.Flags |= NetworkObjectFlags.DestroyWhenStateAuthorityLeaves;
            go.AddComponent<NetworkTransform>();

            // Vật lý 2D top-down
            var rb = go.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.freezeRotation = true;
            go.AddComponent<CircleCollider2D>();

            var systems = new GameObject("Systems");
            systems.transform.SetParent(go.transform, false);

            CreateSystem<PlayerMovement>(systems.transform, "Movement");
            CreateSystem<PlayerAnimationController>(systems.transform, "Animation");
            go.AddComponent<PlayerController>();

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, PlayerPrefabPath);
            Object.DestroyImmediate(go);
            return prefab.GetComponent<NetworkObject>();
        }

        private static T CreateSystem<T>(Transform parent, string name)
            where T : Component
        {
            var systemObject = new GameObject(name);
            systemObject.transform.SetParent(parent, false);
            return systemObject.AddComponent<T>();
        }

        private static void SetupCamera2D()
        {
            var cam = Camera.main;
            if (cam == null) return;

            cam.orthographic = true;
            cam.orthographicSize = 6f;
            cam.transform.SetPositionAndRotation(new Vector3(0f, 0f, -10f), Quaternion.identity);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.15f, 0.15f, 0.2f);

            if (cam.GetComponent<Gameplay.CameraFollow>() == null)
                cam.gameObject.AddComponent<Gameplay.CameraFollow>();
        }

        private static void AddSceneToBuildSettings(string scenePath)
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.Any(s => s.path == scenePath)) return;

            scenes.Insert(0, new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
