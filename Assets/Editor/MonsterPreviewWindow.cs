using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Kéo prefab quái vào để xem preview và chạy thử từng AnimationClip
/// trong Animator của prefab mà không cần mở Scene hay Play mode.
/// </summary>
public sealed class MonsterPreviewWindow : EditorWindow
{
    private const float SidePanelWidth = 260f;

    private GameObject prefab;
    private GameObject instance;
    private PreviewRenderUtility preview;

    private readonly List<ClipEntry> clips = new List<ClipEntry>();
    private int selectedClip = -1;
    private Vector2 clipListScroll;

    private bool isPlaying = true;
    private bool loop = true;
    private float speed = 1f;
    private float time;
    private double lastUpdateTime;

    private bool flipX;
    private float zoom = 1f;
    private Vector2 pan;
    private Bounds frameBounds;
    private Color backgroundColor = new Color(0.22f, 0.22f, 0.22f, 1f);

    private struct ClipEntry
    {
        public Animator Animator;
        public AnimationClip Clip;
        public string Label;
    }

    [MenuItem("Tools/Monsters/Monster Previewer")]
    private static void OpenWindow()
    {
        MonsterPreviewWindow window = GetWindow<MonsterPreviewWindow>("Monster Preview");
        window.TryUseSelectedPrefab();
        window.Show();
    }

    [MenuItem("Assets/Monsters/Preview Monster", false, 2000)]
    private static void OpenWindowForSelectedPrefab()
    {
        OpenWindow();
    }

    [MenuItem("Assets/Monsters/Preview Monster", true)]
    private static bool ValidateOpenWindowForSelectedPrefab()
    {
        return Selection.activeObject is GameObject go && PrefabUtility.IsPartOfPrefabAsset(go);
    }

    private void OnEnable()
    {
        minSize = new Vector2(640f, 400f);
        lastUpdateTime = EditorApplication.timeSinceStartup;
        EditorApplication.update += OnEditorUpdate;

        if (prefab != null)
        {
            LoadPrefab(prefab);
        }
    }

    private void OnDisable()
    {
        EditorApplication.update -= OnEditorUpdate;
        DestroyInstance();

        if (preview != null)
        {
            preview.Cleanup();
            preview = null;
        }
    }

    private void TryUseSelectedPrefab()
    {
        if (Selection.activeObject is GameObject go && PrefabUtility.IsPartOfPrefabAsset(go))
        {
            LoadPrefab(go);
        }
    }

    private void OnGUI()
    {
        HandleDragAndDrop(new Rect(0f, 0f, position.width, position.height));

        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(SidePanelWidth)))
            {
                DrawSidePanel();
            }

            Rect previewRect = GUILayoutUtility.GetRect(
                10f, 10000f, 10f, 10000f,
                GUILayout.ExpandWidth(true),
                GUILayout.ExpandHeight(true));
            DrawPreview(previewRect);
        }
    }

    private void DrawSidePanel()
    {
        EditorGUILayout.HelpBox("Kéo prefab quái vào cửa sổ này (hoặc ô bên dưới).", MessageType.Info);

        EditorGUI.BeginChangeCheck();
        GameObject newPrefab = (GameObject)EditorGUILayout.ObjectField("Prefab", prefab, typeof(GameObject), false);
        if (EditorGUI.EndChangeCheck())
        {
            LoadPrefab(newPrefab);
        }

        if (instance == null)
        {
            return;
        }

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField($"Animations ({clips.Count})", EditorStyles.boldLabel);

        if (clips.Count == 0)
        {
            EditorGUILayout.HelpBox("Prefab không có Animator hoặc controller không có clip.", MessageType.Warning);
        }

        clipListScroll = EditorGUILayout.BeginScrollView(clipListScroll, GUILayout.ExpandHeight(true));
        for (int i = 0; i < clips.Count; i++)
        {
            bool isSelected = i == selectedClip;
            GUIStyle style = isSelected ? EditorStyles.toolbarButton : EditorStyles.miniButton;
            Color previousColor = GUI.backgroundColor;
            if (isSelected)
            {
                GUI.backgroundColor = new Color(0.4f, 0.75f, 1f);
            }

            if (GUILayout.Button(clips[i].Label, style, GUILayout.Height(22f)))
            {
                SelectClip(i);
            }

            GUI.backgroundColor = previousColor;
        }
        EditorGUILayout.EndScrollView();

        DrawPlaybackControls();

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("View", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        flipX = EditorGUILayout.Toggle("Flip X", flipX);
        if (EditorGUI.EndChangeCheck())
        {
            ApplyFlip();
        }

        zoom = EditorGUILayout.Slider("Zoom", zoom, 0.2f, 5f);
        backgroundColor = EditorGUILayout.ColorField("Background", backgroundColor);
        if (GUILayout.Button("Reset view"))
        {
            ResetView();
        }
    }

    private void DrawPlaybackControls()
    {
        if (selectedClip < 0 || selectedClip >= clips.Count)
        {
            return;
        }

        AnimationClip clip = clips[selectedClip].Clip;
        float frameRate = clip.frameRate > 0f ? clip.frameRate : 30f;
        float frameDuration = 1f / frameRate;

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField(clip.name, EditorStyles.boldLabel);
        EditorGUILayout.LabelField(
            $"{clip.length:0.00}s  |  {frameRate:0} fps  |  {Mathf.RoundToInt(clip.length * frameRate)} frames  |  " +
            (clip.isLooping ? "loop" : "once"),
            EditorStyles.miniLabel);

        if (clip.events.Length > 0)
        {
            string events = string.Join(", ", clip.events.Select(e => $"{e.functionName}@{e.time:0.00}"));
            EditorGUILayout.LabelField("Events: " + events, EditorStyles.wordWrappedMiniLabel);
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("|<", GUILayout.Width(30f)))
            {
                isPlaying = false;
                SetTime(Mathf.Max(0f, time - frameDuration));
            }

            if (GUILayout.Button(isPlaying ? "Pause" : "Play"))
            {
                isPlaying = !isPlaying;
                if (isPlaying && time >= clip.length)
                {
                    time = 0f;
                }
                lastUpdateTime = EditorApplication.timeSinceStartup;
            }

            if (GUILayout.Button(">|", GUILayout.Width(30f)))
            {
                isPlaying = false;
                SetTime(Mathf.Min(clip.length, time + frameDuration));
            }
        }

        EditorGUI.BeginChangeCheck();
        float newTime = EditorGUILayout.Slider("Time", time, 0f, clip.length);
        if (EditorGUI.EndChangeCheck())
        {
            isPlaying = false;
            SetTime(newTime);
        }

        loop = EditorGUILayout.Toggle("Loop", loop);
        speed = EditorGUILayout.Slider("Speed", speed, 0.05f, 3f);
    }

    private void DrawPreview(Rect rect)
    {
        if (Event.current.type == EventType.Repaint)
        {
            EditorGUI.DrawRect(rect, backgroundColor);
        }

        if (instance == null || preview == null)
        {
            GUI.Label(rect, "Kéo prefab quái vào đây", CenteredLabel());
            return;
        }

        HandlePreviewInput(rect);

        if (Event.current.type != EventType.Repaint)
        {
            return;
        }

        Camera camera = preview.camera;
        float aspect = rect.width / Mathf.Max(1f, rect.height);
        float halfHeight = Mathf.Max(frameBounds.extents.y, frameBounds.extents.x / aspect) * 1.15f;
        camera.orthographic = true;
        camera.orthographicSize = Mathf.Max(0.1f, halfHeight / zoom);
        camera.transform.position = new Vector3(frameBounds.center.x + pan.x, frameBounds.center.y + pan.y, -10f);
        camera.transform.rotation = Quaternion.identity;
        camera.nearClipPlane = 0.01f;
        camera.farClipPlane = 100f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = backgroundColor;

        preview.BeginPreview(rect, GUIStyle.none);
        camera.Render();
        Texture texture = preview.EndPreview();
        GUI.DrawTexture(rect, texture, ScaleMode.StretchToFill, false);

        GUI.Label(
            new Rect(rect.x + 6f, rect.yMax - 20f, rect.width - 12f, 18f),
            "Kéo chuột: pan  |  Scroll: zoom  |  Double click: reset",
            EditorStyles.miniLabel);
    }

    private void HandlePreviewInput(Rect rect)
    {
        Event e = Event.current;
        if (!rect.Contains(e.mousePosition))
        {
            return;
        }

        switch (e.type)
        {
            case EventType.ScrollWheel:
                zoom = Mathf.Clamp(zoom * (e.delta.y > 0f ? 0.9f : 1.1f), 0.2f, 5f);
                e.Use();
                Repaint();
                break;

            case EventType.MouseDrag:
                float unitsPerPixel = preview.camera.orthographicSize * 2f / Mathf.Max(1f, rect.height);
                pan -= new Vector2(e.delta.x, -e.delta.y) * unitsPerPixel;
                e.Use();
                Repaint();
                break;

            case EventType.MouseDown when e.clickCount == 2:
                ResetView();
                e.Use();
                break;
        }
    }

    private void HandleDragAndDrop(Rect rect)
    {
        Event e = Event.current;
        if ((e.type != EventType.DragUpdated && e.type != EventType.DragPerform) || !rect.Contains(e.mousePosition))
        {
            return;
        }

        GameObject dragged = DragAndDrop.objectReferences.OfType<GameObject>()
            .FirstOrDefault(PrefabUtility.IsPartOfPrefabAsset);
        if (dragged == null)
        {
            return;
        }

        DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
        if (e.type == EventType.DragPerform)
        {
            DragAndDrop.AcceptDrag();
            LoadPrefab(dragged);
        }

        e.Use();
    }

    private void OnEditorUpdate()
    {
        double now = EditorApplication.timeSinceStartup;
        float deltaTime = (float)(now - lastUpdateTime);
        lastUpdateTime = now;

        if (!isPlaying || instance == null || selectedClip < 0 || selectedClip >= clips.Count)
        {
            return;
        }

        AnimationClip clip = clips[selectedClip].Clip;
        float nextTime = time + deltaTime * speed;
        if (nextTime > clip.length)
        {
            if (loop && clip.length > 0f)
            {
                nextTime %= clip.length;
            }
            else
            {
                nextTime = clip.length;
                isPlaying = false;
            }
        }

        SetTime(nextTime);
    }

    private void LoadPrefab(GameObject newPrefab)
    {
        DestroyInstance();
        prefab = newPrefab;
        clips.Clear();
        selectedClip = -1;

        if (prefab == null)
        {
            Repaint();
            return;
        }

        if (preview == null)
        {
            preview = new PreviewRenderUtility();
        }

        instance = preview.InstantiatePrefabInScene(prefab);
        instance.transform.position = Vector3.zero;
        CollectClips();

        int defaultClip = clips.FindIndex(c => c.Clip.name.ToLowerInvariant().Contains("idle"));
        SelectClip(defaultClip >= 0 ? defaultClip : (clips.Count > 0 ? 0 : -1));

        ApplyFlip();
        ResetView();
    }

    private void CollectClips()
    {
        Animator[] animators = instance.GetComponentsInChildren<Animator>(true);
        bool prefixAnimatorName = animators.Length > 1;

        foreach (Animator animator in animators)
        {
            RuntimeAnimatorController controller = animator.runtimeAnimatorController;
            if (controller == null)
            {
                continue;
            }

            foreach (AnimationClip clip in controller.animationClips.Where(c => c != null).Distinct().OrderBy(c => c.name))
            {
                clips.Add(new ClipEntry
                {
                    Animator = animator,
                    Clip = clip,
                    Label = prefixAnimatorName ? $"{animator.name} / {clip.name}" : clip.name,
                });
            }
        }
    }

    private void SelectClip(int index)
    {
        selectedClip = index;
        time = 0f;
        isPlaying = true;
        lastUpdateTime = EditorApplication.timeSinceStartup;
        SetTime(0f);
    }

    private void SetTime(float newTime)
    {
        time = newTime;
        if (instance != null && selectedClip >= 0 && selectedClip < clips.Count)
        {
            ClipEntry entry = clips[selectedClip];
            if (entry.Animator != null)
            {
                entry.Clip.SampleAnimation(entry.Animator.gameObject, time);
            }
        }

        Repaint();
    }

    private void ApplyFlip()
    {
        if (instance == null)
        {
            return;
        }

        Vector3 scale = prefab.transform.localScale;
        scale.x = Mathf.Abs(scale.x) * (flipX ? -1f : 1f);
        instance.transform.localScale = scale;
        Repaint();
    }

    private void ResetView()
    {
        zoom = 1f;
        pan = Vector2.zero;
        frameBounds = CalculateBounds();
        Repaint();
    }

    private Bounds CalculateBounds()
    {
        Renderer[] renderers = instance != null
            ? instance.GetComponentsInChildren<Renderer>()
                .Where(r => r.enabled && !(r is ParticleSystemRenderer))
                .ToArray()
            : new Renderer[0];

        if (renderers.Length == 0)
        {
            return new Bounds(Vector3.zero, Vector3.one * 2f);
        }

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            bounds.Encapsulate(renderers[i].bounds);
        }

        return bounds;
    }

    private void DestroyInstance()
    {
        if (instance != null)
        {
            DestroyImmediate(instance);
            instance = null;
        }
    }

    private static GUIStyle CenteredLabel()
    {
        return new GUIStyle(EditorStyles.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 14,
        };
    }
}
