using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Rebuilds the UI prefabs through Unity's serializer. The old UI files were
/// hand-authored YAML, so this tool replaces them with normal Unity prefabs.
/// </summary>
public static class RebuildUIHudPrefabs
{
    private const string ScenePath = "Assets/Scenes/UI.unity";
    private const string PrefabFolder = "Assets/Prefabs/UI";
    private const string SkillPrefabPath = PrefabFolder + "/SkillButton.prefab";
    private const string AttackPrefabPath = PrefabFolder + "/BasicAttackButton.prefab";

    [MenuItem("Tools/UI/Rebuild HUD Prefabs")]
    public static void RebuildFromMenu()
    {
        Rebuild();
    }

    // Also usable with Unity -executeMethod RebuildUIHudPrefabs.Rebuild.
    public static void Rebuild()
    {
        EnsureFolder();

        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        GameObject canvas = FindOrCreateCanvas(scene);
        Transform hud = FindOrCreateChild(canvas.transform, "GameplayHUD");
        ClearChildren(hud);

        // Save the scene after detaching the malformed prefab instances so Unity
        // no longer keeps references to the legacy assets while they are removed.
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        RemoveOldPrefabAssets();
        AssetDatabase.Refresh();

        GameObject skillAsset = CreateSkillPrefab();
        GameObject attackAsset = CreateBasicAttackPrefab();
        GameObject skillOrbit = CreateSkillOrbit(hud, new Vector2(790f, -240f));
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        AddInstance(skillAsset, skillOrbit.transform, "Skill_01", Vector2.zero, 0);
        AddInstance(skillAsset, skillOrbit.transform, "Skill_02", Vector2.zero, 1);
        AddInstance(skillAsset, skillOrbit.transform, "Skill_03", Vector2.zero, 2);
        AddInstance(skillAsset, skillOrbit.transform, "Skill_04", Vector2.zero, 3);
        AddInstance(attackAsset, hud, "BasicAttack", new Vector2(790f, -240f), 1);
        skillOrbit.GetComponent<CircleLayoutGroup>().RefreshLayout();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("UI rebuilt: four skill instances are arranged by CircleLayoutGroup around BasicAttack.");
    }

    private static void EnsureFolder()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Prefabs"))
        {
            AssetDatabase.CreateFolder("Assets", "Prefabs");
        }

        if (!AssetDatabase.IsValidFolder(PrefabFolder))
        {
            AssetDatabase.CreateFolder("Assets/Prefabs", "UI");
        }
    }

    private static GameObject FindOrCreateCanvas(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == "UICanvas")
            {
                Canvas existingCanvas = root.GetComponent<Canvas>();
                if (existingCanvas == null)
                {
                    existingCanvas = root.AddComponent<Canvas>();
                }

                existingCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                if (root.GetComponent<CanvasScaler>() == null)
                {
                    CanvasScaler scaler = root.AddComponent<CanvasScaler>();
                    scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                    scaler.referenceResolution = new Vector2(1920f, 1080f);
                    scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                    scaler.matchWidthOrHeight = 1f; // Landscape: the height stays 1080 units on every aspect ratio, wider screens get more width.
                }

                if (root.GetComponent<GraphicRaycaster>() == null)
                {
                    root.AddComponent<GraphicRaycaster>();
                }

                return root;
            }
        }

        GameObject canvasObject = new GameObject("UICanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        SceneManager.MoveGameObjectToScene(canvasObject, scene);
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        CanvasScaler canvasScaler = canvasObject.GetComponent<CanvasScaler>();
        canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        canvasScaler.referenceResolution = new Vector2(1920f, 1080f);
        canvasScaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        canvasScaler.matchWidthOrHeight = 1f; // Landscape: the height stays 1080 units on every aspect ratio, wider screens get more width.
        return canvasObject;
    }

    private static Transform FindOrCreateChild(Transform parent, string childName)
    {
        Transform child = parent.Find(childName);
        if (child != null)
        {
            return child;
        }

        GameObject childObject = new GameObject(childName, typeof(RectTransform));
        childObject.transform.SetParent(parent, false);
        RectTransform rect = childObject.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        return rect;
    }

    private static void ClearChildren(Transform parent)
    {
        List<GameObject> children = new List<GameObject>();
        foreach (Transform child in parent)
        {
            children.Add(child.gameObject);
        }

        foreach (GameObject child in children)
        {
            Object.DestroyImmediate(child);
        }
    }

    private static void RemoveOldPrefabAssets()
    {
        string[] pathsToRemove =
        {
            "Assets/Prefabs/UI/SkillButton_01.prefab",
            "Assets/Prefabs/UI/SkillButton_02.prefab",
            "Assets/Prefabs/UI/SkillButton_03.prefab",
            "Assets/Prefabs/UI/SkillButton_04.prefab",
            SkillPrefabPath,
            AttackPrefabPath
        };

        foreach (string path in pathsToRemove)
        {
            if (AssetDatabase.LoadMainAssetAtPath(path) != null)
            {
                AssetDatabase.DeleteAsset(path);
            }

            // The fallback handles malformed legacy YAML that Unity cannot import
            // normally. These are exact files inside the requested UI prefab folder.
            DeleteIfStillPresent(path);
            DeleteIfStillPresent(path + ".meta");
        }
    }

    private static void DeleteIfStillPresent(string assetPath)
    {
        string fullPath = Path.GetFullPath(assetPath);
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }
    }

    private static GameObject CreateSkillPrefab()
    {
        GameObject root = CreateRoot("SkillButton", 190f, 190f);
        Button button = root.AddComponent<Button>();
        CreateSegmentedRing(root.transform);

        Text ring = CreateText(root.transform, "MaxLevelBorder", "○", 180, new Color(1f, 0.83f, 0.1f), Vector2.zero, new Vector2(190f, 190f));
        Text icon = CreateText(root.transform, "SkillIconPlaceholder", "●", 132, new Color(0.95f, 0.48f, 0.08f), Vector2.zero, new Vector2(150f, 150f));
        CreateText(root.transform, "CooldownText", "12", 42, Color.white, new Vector2(0f, -2f), new Vector2(150f, 150f));
        CreateText(root.transform, "UpgradeButton", "+", 58, new Color(1f, 0.88f, 0.2f), new Vector2(62f, 62f), new Vector2(66f, 66f));
        CreateText(root.transform, "MaxLevelPips", "•••••", 15, new Color(1f, 0.9f, 0.25f), new Vector2(0f, -77f), new Vector2(120f, 24f));

        ring.raycastTarget = false;
        Object.DestroyImmediate(root.transform.Find("MaxLevelBorder").gameObject);
        button.targetGraphic = icon;
        GameObject prefab = SavePrefab(root, SkillPrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static SegmentedRingGraphic CreateSegmentedRing(Transform parent)
    {
        GameObject ringObject = new GameObject("SegmentedRing", typeof(RectTransform));
        ringObject.transform.SetParent(parent, false);

        RectTransform ringRect = ringObject.GetComponent<RectTransform>();
        ringRect.anchorMin = new Vector2(0.5f, 0.5f);
        ringRect.anchorMax = new Vector2(0.5f, 0.5f);
        ringRect.pivot = new Vector2(0.5f, 0.5f);
        ringRect.sizeDelta = new Vector2(190f, 190f);
        ringRect.anchoredPosition = Vector2.zero;

        SegmentedRingGraphic ring = ringObject.AddComponent<SegmentedRingGraphic>();
        ring.segmentCount = 3;
        ring.radius = 90f;
        ring.thickness = 8f;
        ring.gapAngle = 6f;
        ring.startAngle = 90f;
        ring.clockwise = false;
        ring.filledSegments = 3;
        ring.activeSegmentColor = new Color(1f, 0.83f, 0.1f, 1f);
        ring.inactiveSegmentColor = new Color(1f, 0.83f, 0.1f, 0.2f);
        ring.raycastTarget = false;
        return ring;
    }

    private static GameObject CreateBasicAttackPrefab()
    {
        GameObject root = CreateRoot("BasicAttackButton", 285f, 285f);
        Button button = root.AddComponent<Button>();

        CreateText(root.transform, "AttackBorder", "○", 270, new Color(0.15f, 0.65f, 0.95f), Vector2.zero, new Vector2(285f, 285f));
        Text icon = CreateText(root.transform, "AttackIconPlaceholder", "●", 196, new Color(0.15f, 0.55f, 0.8f), Vector2.zero, new Vector2(215f, 215f));
        CreateText(root.transform, "AttackLabel", "ĐÁNH", 27, Color.white, new Vector2(0f, -95f), new Vector2(160f, 36f));

        button.targetGraphic = icon;
        GameObject prefab = SavePrefab(root, AttackPrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static GameObject CreateSkillOrbit(Transform parent, Vector2 centerPosition)
    {
        GameObject orbitObject = new GameObject("SkillOrbit", typeof(RectTransform));
        orbitObject.transform.SetParent(parent, false);

        RectTransform orbitRect = orbitObject.GetComponent<RectTransform>();
        orbitRect.anchorMin = new Vector2(0.5f, 0.5f);
        orbitRect.anchorMax = new Vector2(0.5f, 0.5f);
        orbitRect.pivot = new Vector2(0.5f, 0.5f);
        orbitRect.sizeDelta = Vector2.one;
        orbitRect.anchoredPosition = centerPosition;

        CircleLayoutGroup layout = orbitObject.AddComponent<CircleLayoutGroup>();
        layout.radius = 190f;
        layout.startAngle = 90f;
        layout.arc = 135f;
        layout.useFullCircle = false;
        layout.clockwise = false;
        layout.rotateChildren = false;
        return orbitObject;
    }

    private static GameObject CreateRoot(string name, float width, float height)
    {
        GameObject root = new GameObject(name, typeof(RectTransform));
        RectTransform rect = root.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(width, height);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        return root;
    }

    private static Text CreateText(Transform parent, string name, string value, int fontSize, Color color, Vector2 position, Vector2 size)
    {
        GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(Text));
        textObject.transform.SetParent(parent, false);
        RectTransform rect = textObject.GetComponent<RectTransform>();
        rect.sizeDelta = size;
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;

        Text text = textObject.GetComponent<Text>();
        text.text = value;
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = fontSize;
        text.color = color;
        text.alignment = TextAnchor.MiddleCenter;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        return text;
    }

    private static GameObject SavePrefab(GameObject source, string path)
    {
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(source, path);
        if (prefab == null)
        {
            throw new System.Exception("Could not create prefab: " + path);
        }

        return prefab;
    }

    private static void AddInstance(GameObject prefab, Transform parent, string instanceName, Vector2 position, int siblingIndex)
    {
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        instance.name = instanceName;
        RectTransform rect = instance.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.localScale = Vector3.one;
        instance.transform.SetSiblingIndex(siblingIndex);
    }
}
