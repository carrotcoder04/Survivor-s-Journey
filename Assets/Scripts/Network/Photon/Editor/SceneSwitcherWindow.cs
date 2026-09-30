using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public class SceneSwitcherWindow : EditorWindow
{
    private Vector2 scrollPosition;

    private void OnEnable()
    {
        titleContent = new GUIContent("Scene Switch");
        autoRepaintOnSceneChange = true;
    }

    [MenuItem("TOOL/Scene Switch")]
    private static void Open()
    {
        GetWindow<SceneSwitcherWindow>("Scene Switch");
    }

    private void OnGUI()
    {
        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);
        foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
        {
            if (string.IsNullOrEmpty(scene.path) || !scene.enabled)
                continue;

            DrawSceneButton(scene.path);
        }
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

        bool clicked = GUILayout.Button(name,
            new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleCenter },
            GUILayout.Height(32));
        GUI.backgroundColor = originalColor;

        if (clicked && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            EditorSceneManager.OpenScene(path);
        }
    }
}
