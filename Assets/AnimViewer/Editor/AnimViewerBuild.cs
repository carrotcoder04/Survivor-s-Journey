using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace AnimViewer.EditorTools
{
    /// <summary>
    /// Generates the AnimViewer scene and builds it alone as a separate Android app ("Anim Viewer").
    /// Player settings touched for the build are restored afterwards so the game build is unaffected.
    /// Batch: Unity -batchmode -quit -projectPath . -executeMethod AnimViewer.EditorTools.AnimViewerBuild.BuildApk
    /// </summary>
    public static class AnimViewerBuild
    {
        public const string ScenePath = "Assets/AnimViewer/AnimViewer.unity";
        private const string ProductName = "Anim Viewer";
        private const string ApplicationId = "com.survivorsjourney.animviewer";
        private const string OutputPath = "Builds/AnimViewer.apk";

        [MenuItem("Tools/Anim Viewer/Create Scene")]
        private static void CreateSceneMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            CreateScene(AnimViewerCatalogBuilder.Rebuild());
        }

        public static void CreateScene(AnimViewerCatalog catalog)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AnimViewerCameraControl));
            cameraObject.tag = "MainCamera";
            cameraObject.transform.position = new Vector3(0f, 0f, -10f);
            var camera = cameraObject.GetComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 5f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(0x38, 0x38, 0x38, 0xFF);

            // The main camera only covers the view area; this one clears the whole screen behind the UI,
            // otherwise the overlay UI draws over stale pixels and old labels ghost through.
            var background = new GameObject("Background Camera", typeof(Camera)).GetComponent<Camera>();
            background.depth = camera.depth - 1f;
            background.cullingMask = 0;
            background.clearFlags = CameraClearFlags.SolidColor;
            background.backgroundColor = Color.black;

            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

            var viewer = new GameObject("AnimViewer", typeof(AnimViewerStage), typeof(AnimViewerUI));
            var ui = new SerializedObject(viewer.GetComponent<AnimViewerUI>());
            ui.FindProperty("catalog").objectReferenceValue = catalog;
            ui.FindProperty("stage").objectReferenceValue = viewer.GetComponent<AnimViewerStage>();
            ui.FindProperty("cameraControl").objectReferenceValue = cameraObject.GetComponent<AnimViewerCameraControl>();
            ui.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"[AnimViewer] Scene saved: {ScenePath}");
        }

        [MenuItem("Build/Build Anim Viewer (Android APK)")]
        public static void BuildApk()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
            {
                Fail("Chưa cài Android Build Support cho bản Unity này.");
                return;
            }
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            string previousScene = SceneManager.GetActiveScene().path;
            CreateScene(AnimViewerCatalogBuilder.Rebuild());

            string oldProductName = PlayerSettings.productName;
            string oldApplicationId = PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.Android);
            UIOrientation oldOrientation = PlayerSettings.defaultInterfaceOrientation;
            ScriptingImplementation oldBackend = PlayerSettings.GetScriptingBackend(BuildTargetGroup.Android);
            AndroidArchitecture oldArchitectures = PlayerSettings.Android.targetArchitectures;
            bool oldAppBundle = EditorUserBuildSettings.buildAppBundle;
            bool failed = false;

            try
            {
                PlayerSettings.productName = ProductName;
                PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, ApplicationId);
                PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
                // ARM64 needs IL2CPP; many current phones no longer run 32-bit ARMv7 apps.
                PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                EditorUserBuildSettings.buildAppBundle = false;

                Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
                BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = OutputPath,
                    target = BuildTarget.Android,
                    targetGroup = BuildTargetGroup.Android,
                    options = BuildOptions.None
                });

                if (report.summary.result == BuildResult.Succeeded)
                {
                    float megabytes = new FileInfo(OutputPath).Length / (1024f * 1024f);
                    Debug.Log($"[AnimViewer] APK OK: {Path.GetFullPath(OutputPath)} ({megabytes:0.0} MB)");
                }
                else
                {
                    Debug.LogError($"[AnimViewer] Build {report.summary.result}, {report.summary.totalErrors} lỗi.");
                    failed = true;
                }
            }
            finally
            {
                PlayerSettings.productName = oldProductName;
                PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, oldApplicationId);
                PlayerSettings.defaultInterfaceOrientation = oldOrientation;
                PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, oldBackend);
                PlayerSettings.Android.targetArchitectures = oldArchitectures;
                EditorUserBuildSettings.buildAppBundle = oldAppBundle;
                AssetDatabase.SaveAssets();

                if (!Application.isBatchMode && !string.IsNullOrEmpty(previousScene))
                    EditorSceneManager.OpenScene(previousScene);
            }

            // Exit only after the finally above restored the player settings.
            if (failed && Application.isBatchMode)
                EditorApplication.Exit(1);
        }

        private static void Fail(string message)
        {
            Debug.LogError($"[AnimViewer] {message}");
            if (Application.isBatchMode)
                EditorApplication.Exit(1);
        }
    }
}
