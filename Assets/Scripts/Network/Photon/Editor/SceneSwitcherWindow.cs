using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public class SceneSwitcherWindow : EditorWindow
{
    private Vector2 scrollPosition;
    private List<string> otherScenes;

    private void OnEnable()
    {
        titleContent = new GUIContent("Scene Switch");
        autoRepaintOnSceneChange = true;
        RefreshOtherScenes();
        EditorApplication.projectChanged += RefreshOtherScenes;
    }

    private void OnDisable()
    {
        EditorApplication.projectChanged -= RefreshOtherScenes;
    }

    private void RefreshOtherScenes()
    {
        HashSet<string> buildPaths = new HashSet<string>(
            EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path));
        otherScenes = AssetDatabase.FindAssets("t:Scene", new[] { "Assets" })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => !buildPaths.Contains(p))
            .OrderBy(Path.GetFileNameWithoutExtension)
            .ToList();
    }

    [MenuItem("TOOL/Scene Switch")]
    private static void Open()
    {
        GetWindow<SceneSwitcherWindow>("Scene Switch");
    }

    private void OnGUI()
    {
        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);
        EditorGUILayout.LabelField("Build Scenes", EditorStyles.boldLabel);
        foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
        {
            if (string.IsNullOrEmpty(scene.path) || !scene.enabled)
                continue;

            DrawSceneButton(scene.path);
        }

        EditorGUILayout.Space(8);
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("Other Scenes", EditorStyles.boldLabel);
        if (GUILayout.Button("Refresh", GUILayout.Width(60)))
            RefreshOtherScenes();
        EditorGUILayout.EndHorizontal();
        foreach (string path in otherScenes)
            DrawSceneButton(path);
        EditorGUILayout.EndScrollView();
    }

    private void OnInspectorUpdate()
    {
        Repaint();
    }

    private static void DrawSceneButton(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        Color originalColor = GUI.backgroundColor;
        if (SceneManager.GetActiveScene().path == path)
            GUI.backgroundColor = Color.green;

        bool clicked = GUILayout.Button(new GUIContent(name, path),
            new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleCenter },
            GUILayout.Height(32));
        GUI.backgroundColor = originalColor;

        if (clicked && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            EditorSceneManager.OpenScene(path);
        }
    }
}
