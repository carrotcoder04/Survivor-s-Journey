using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Places every prefab in a selected Project folder into the active Scene so
/// effects can be inspected together instead of opening them one by one.
/// </summary>
public sealed class EffectPrefabGalleryWindow : EditorWindow
{
    private const string GalleryRootName = "__EffectPrefabGallery";

    private DefaultAsset prefabFolder;
    private bool includeSubfolders = true;
    private int columns = 5;
    private float spacing = 3f;
    private bool simulateParticles = true;
    private float previewTime = 0.5f;
    private bool useSceneViewPivot = true;
    private Vector3 customOrigin = Vector3.zero;

    private readonly List<string> prefabPaths = new List<string>();
    private Vector2 prefabListScroll;

    [MenuItem("Tools/Effects/Prefab Gallery")]
    private static void OpenWindow()
    {
        EffectPrefabGalleryWindow window = GetWindow<EffectPrefabGalleryWindow>("Effect Gallery");
        window.TryUseSelectedFolder();
        window.RefreshPrefabList();
        window.Show();
    }

    [MenuItem("Assets/Effects/Show Prefab Gallery", false, 2000)]
    private static void OpenWindowForSelectedFolder()
    {
        EffectPrefabGalleryWindow window = GetWindow<EffectPrefabGalleryWindow>("Effect Gallery");
        window.TryUseSelectedFolder();
        window.RefreshPrefabList();
        window.Show();
    }

    [MenuItem("Assets/Effects/Show Prefab Gallery", true)]
    private static bool ValidateOpenWindowForSelectedFolder()
    {
        string selectedPath = AssetDatabase.GetAssetPath(Selection.activeObject);
        return !string.IsNullOrEmpty(selectedPath) && AssetDatabase.IsValidFolder(selectedPath);
    }

    private void OnEnable()
    {
        minSize = new Vector2(360f, 520f);
        TryUseSelectedFolder();
        RefreshPrefabList();
    }

    private void OnGUI()
    {
        EditorGUILayout.HelpBox(
            "Chọn folder chứa effect prefab, sau đó build một gallery trong Scene. " +
            "Các object được tạo dưới __EffectPrefabGallery và có thể Undo.",
            MessageType.Info);

        EditorGUI.BeginChangeCheck();
        prefabFolder = (DefaultAsset)EditorGUILayout.ObjectField(
            "Prefab folder",
            prefabFolder,
            typeof(DefaultAsset),
            false);

        if (EditorGUI.EndChangeCheck())
        {
            RefreshPrefabList();
        }

        string folderPath = GetValidFolderPath();
        if (prefabFolder != null && string.IsNullOrEmpty(folderPath))
        {
            EditorGUILayout.HelpBox("Asset này không phải là một folder trong Project.", MessageType.Warning);
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Use selected folder"))
            {
                TryUseSelectedFolder();
                RefreshPrefabList();
            }

            if (GUILayout.Button("Refresh list"))
            {
                RefreshPrefabList();
            }
        }

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("Layout", EditorStyles.boldLabel);
        bool previousIncludeSubfolders = includeSubfolders;
        includeSubfolders = EditorGUILayout.Toggle("Include subfolders", includeSubfolders);
        if (previousIncludeSubfolders != includeSubfolders)
        {
            RefreshPrefabList();
        }

        columns = EditorGUILayout.IntSlider("Columns", columns, 1, 20);
        spacing = Mathf.Max(0.01f, EditorGUILayout.FloatField("Spacing", spacing));
        useSceneViewPivot = EditorGUILayout.Toggle("Start at Scene view pivot", useSceneViewPivot);

        if (!useSceneViewPivot)
        {
            customOrigin = EditorGUILayout.Vector3Field("Start position", customOrigin);
        }
        else
        {
            EditorGUILayout.LabelField("Start position", GetSceneViewPivotLabel());
        }

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("Particle preview", EditorStyles.boldLabel);
        simulateParticles = EditorGUILayout.Toggle("Simulate ParticleSystems", simulateParticles);
        using (new EditorGUI.DisabledScope(!simulateParticles))
        {
            previewTime = Mathf.Max(0f, EditorGUILayout.FloatField("Preview time (s)", previewTime));
        }

        EditorGUILayout.Space(8f);
        DrawPrefabList(folderPath);

        EditorGUILayout.Space(8f);
        using (new EditorGUI.DisabledScope(prefabPaths.Count == 0))
        {
            if (GUILayout.Button("Build / Rebuild Gallery", GUILayout.Height(32f)))
            {
                BuildGallery();
            }
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(FindGalleryRoots().Count == 0))
            {
                if (GUILayout.Button("Focus gallery"))
                {
                    FocusGallery();
                }

                if (GUILayout.Button("Clear gallery"))
                {
                    ClearGallery();
                }
            }
        }
    }

    private void DrawPrefabList(string folderPath)
    {
        if (string.IsNullOrEmpty(folderPath))
        {
            EditorGUILayout.HelpBox("Hãy chọn một folder trong Project để quét prefab.", MessageType.None);
            return;
        }

        EditorGUILayout.LabelField(
            string.Format("Found {0} prefab{1}", prefabPaths.Count, prefabPaths.Count == 1 ? string.Empty : "s"),
            EditorStyles.boldLabel);

        if (prefabPaths.Count == 0)
        {
            EditorGUILayout.HelpBox("Không tìm thấy prefab trong folder này.", MessageType.Warning);
            return;
        }

        float listHeight = Mathf.Clamp(prefabPaths.Count * 18f, 36f, 170f);
        prefabListScroll = EditorGUILayout.BeginScrollView(prefabListScroll, GUILayout.Height(listHeight));
        for (int i = 0; i < prefabPaths.Count; i++)
        {
            string path = prefabPaths[i];
            EditorGUILayout.LabelField(
                string.Format("{0}. {1}", i + 1, Path.GetFileNameWithoutExtension(path)),
                EditorStyles.miniLabel);
        }

        EditorGUILayout.EndScrollView();
    }

    private void RefreshPrefabList()
    {
        prefabPaths.Clear();

        string folderPath = GetValidFolderPath();
        if (string.IsNullOrEmpty(folderPath))
        {
            Repaint();
            return;
        }

        string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { folderPath });
        for (int i = 0; i < prefabGuids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(prefabGuids[i]);
            if (string.IsNullOrEmpty(path))
            {
                continue;
            }

            if (!includeSubfolders && !IsDirectChildOfFolder(path, folderPath))
            {
                continue;
            }

            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null)
            {
                prefabPaths.Add(path);
            }
        }

        prefabPaths.Sort(StringComparer.OrdinalIgnoreCase);
        Repaint();
    }

    private void BuildGallery()
    {
        if (prefabPaths.Count == 0)
        {
            ShowNotification(new GUIContent("No prefab found in the selected folder."));
            return;
        }

        Scene activeScene = SceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            EditorUtility.DisplayDialog("Effect Gallery", "Hãy mở một Scene trước khi build gallery.", "OK");
            return;
        }

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Build Effect Prefab Gallery");

        DestroyGalleryRoots();

        GameObject galleryRoot = new GameObject(GalleryRootName);
        Undo.RegisterCreatedObjectUndo(galleryRoot, "Create Effect Prefab Gallery");
        galleryRoot.transform.position = GetGalleryOrigin();
        galleryRoot.transform.rotation = Quaternion.identity;
        galleryRoot.transform.localScale = Vector3.one;

        int placedCount = 0;
        for (int i = 0; i < prefabPaths.Count; i++)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPaths[i]);
            if (prefab == null)
            {
                continue;
            }

            GameObject instance = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
            if (instance == null)
            {
                continue;
            }

            Undo.RegisterCreatedObjectUndo(instance, "Create Effect Preview");
            Undo.SetTransformParent(instance.transform, galleryRoot.transform, "Parent Effect Preview");

            int column = placedCount % Mathf.Max(1, columns);
            int row = placedCount / Mathf.Max(1, columns);
            instance.transform.localPosition = new Vector3(column * spacing, -row * spacing, 0f);
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;
            instance.name = prefab.name;

            if (simulateParticles)
            {
                SimulateParticleSystems(instance);
            }

            placedCount++;
        }

        EditorSceneManager.MarkSceneDirty(activeScene);
        Undo.CollapseUndoOperations(undoGroup);

        Selection.activeGameObject = galleryRoot;
        FocusGallery();
        SceneView.RepaintAll();
        EditorApplication.QueuePlayerLoopUpdate();
        ShowNotification(new GUIContent(string.Format("Displayed {0} effect prefab{1}.", placedCount, placedCount == 1 ? string.Empty : "s")));
    }

    private void SimulateParticleSystems(GameObject instance)
    {
        ParticleSystem[] particleSystems = instance.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < particleSystems.Length; i++)
        {
            ParticleSystem particleSystem = particleSystems[i];
            particleSystem.Simulate(previewTime, true, true, true);
            particleSystem.Pause();
        }
    }

    private void ClearGallery()
    {
        List<GameObject> roots = FindGalleryRoots();
        if (roots.Count == 0)
        {
            return;
        }

        Scene activeScene = SceneManager.GetActiveScene();
        for (int i = 0; i < roots.Count; i++)
        {
            Undo.DestroyObjectImmediate(roots[i]);
        }

        if (activeScene.IsValid())
        {
            EditorSceneManager.MarkSceneDirty(activeScene);
        }

        SceneView.RepaintAll();
    }

    private void DestroyGalleryRoots()
    {
        List<GameObject> roots = FindGalleryRoots();
        for (int i = 0; i < roots.Count; i++)
        {
            Undo.DestroyObjectImmediate(roots[i]);
        }
    }

    private void FocusGallery()
    {
        List<GameObject> roots = FindGalleryRoots();
        if (roots.Count == 0)
        {
            return;
        }

        Selection.activeGameObject = roots[0];
        SceneView sceneView = SceneView.lastActiveSceneView;
        if (sceneView != null)
        {
            sceneView.FrameSelected();
        }
    }

    private List<GameObject> FindGalleryRoots()
    {
        List<GameObject> roots = new List<GameObject>();
        Scene activeScene = SceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            return roots;
        }

        GameObject[] sceneRoots = activeScene.GetRootGameObjects();
        for (int i = 0; i < sceneRoots.Length; i++)
        {
            if (sceneRoots[i].name == GalleryRootName)
            {
                roots.Add(sceneRoots[i]);
            }
        }

        return roots;
    }

    private void TryUseSelectedFolder()
    {
        string selectedPath = AssetDatabase.GetAssetPath(Selection.activeObject);
        if (string.IsNullOrEmpty(selectedPath) || !AssetDatabase.IsValidFolder(selectedPath))
        {
            return;
        }

        prefabFolder = AssetDatabase.LoadAssetAtPath<DefaultAsset>(selectedPath);
    }

    private string GetValidFolderPath()
    {
        if (prefabFolder == null)
        {
            return null;
        }

        string folderPath = AssetDatabase.GetAssetPath(prefabFolder);
        return AssetDatabase.IsValidFolder(folderPath) ? folderPath : null;
    }

    private Vector3 GetGalleryOrigin()
    {
        if (!useSceneViewPivot)
        {
            return customOrigin;
        }

        SceneView sceneView = SceneView.lastActiveSceneView;
        return sceneView == null ? Vector3.zero : sceneView.pivot;
    }

    private string GetSceneViewPivotLabel()
    {
        Vector3 pivot = GetGalleryOrigin();
        return string.Format("({0:0.##}, {1:0.##}, {2:0.##})", pivot.x, pivot.y, pivot.z);
    }

    private static bool IsDirectChildOfFolder(string assetPath, string folderPath)
    {
        string assetDirectory = Path.GetDirectoryName(assetPath);
        if (string.IsNullOrEmpty(assetDirectory))
        {
            return false;
        }

        assetDirectory = assetDirectory.Replace('\\', '/');
        return string.Equals(assetDirectory, folderPath, StringComparison.OrdinalIgnoreCase);
    }
}
