using System.Collections.Generic;
using Gameplay.Environment;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Brush-paints grass into a GrassField (GPU instanced). Hold LMB = paint, Shift + LMB = erase, [ / ] = brush size.
/// Every instance keeps a minimum spacing from its neighbours, so repeated strokes fill an area without stacking.
/// </summary>
public class GrassPainterWindow : EditorWindow
{
    private const string PrefabFolder = "Assets/Stylized Grass Shader/Prefabs/";

    private static readonly (string path, float weight)[] DefaultPrototypes =
    {
        ("GrassThick.prefab", 3f),
        ("GrassThin.prefab", 3f),
        ("GrassTall.prefab", 1f),
        ("Flowers/Flower_Aster.prefab", 0.15f),
        ("Flowers/Flower_Chamomile.prefab", 0.15f),
        ("Flowers/Flower_Dandelions.prefab", 0.15f),
        ("Flowers/Flower_Speedwell.prefab", 0.15f),
    };

    [SerializeField] private GrassField field;
    [SerializeField] private bool painting;
    [SerializeField] private float brushRadius = 3f;
    [SerializeField] private float spacing = 0.6f;
    [SerializeField] private float strength = 0.5f;
    [SerializeField] private LayerMask groundMask = ~0;
    [SerializeField] private float fallbackHeight;
    [SerializeField] private bool topDown2D;

    // 2D top-down (camera looks along +Z at the XY plane): field lies on XY behind the sprites, blades lean toward screen-up.
    private const float TopDownDepth = 3f;
    private const float TopDownScale = 0.15f;
    private static readonly Vector3 TopDownTilt = new Vector3(55f, 0f, 0f);

    private readonly Dictionary<Vector2Int, List<int>> grid = new Dictionary<Vector2Int, List<int>>();

    [MenuItem("Tools/Map/Grass Painter")]
    public static void Open() => GetWindow<GrassPainterWindow>("Grass Painter");

    private void OnEnable()
    {
        SceneView.duringSceneGui += OnSceneGUI;
        Undo.undoRedoPerformed += OnUndoRedo;
    }

    private void OnDisable()
    {
        SceneView.duringSceneGui -= OnSceneGUI;
        Undo.undoRedoPerformed -= OnUndoRedo;
    }

    private void OnUndoRedo()
    {
        if (field != null) field.MarkDirty();
        SceneView.RepaintAll();
    }

    private void OnGUI()
    {
        EditorGUILayout.BeginHorizontal();
        field = (GrassField)EditorGUILayout.ObjectField("Grass Field", field, typeof(GrassField), true);
        if (GUILayout.Button("New", GUILayout.Width(50)))
        {
            field = CreateField(topDown2D);
            MatchBrushToScale();
        }
        EditorGUILayout.EndHorizontal();
        topDown2D = EditorGUILayout.Toggle("2D Top-Down (XY plane)", topDown2D);
        if (field != null && GUILayout.Button(topDown2D ? "Apply 2D Top-Down To Field" : "Apply 3D (XZ) To Field"))
        {
            Undo.RecordObjects(new Object[] { field, field.transform }, "Grass Field Orientation");
            ApplyOrientation(field, topDown2D);
            MatchBrushToScale();
        }

        brushRadius = EditorGUILayout.Slider("Brush Radius", brushRadius, 0.05f, 30f);
        spacing = EditorGUILayout.Slider("Spacing (min distance)", spacing, 0.02f, 5f);
        strength = EditorGUILayout.Slider("Strength", strength, 0.01f, 1f);
        groundMask = LayerMaskField("Ground Layers", groundMask);
        fallbackHeight = EditorGUILayout.FloatField("Fallback Height (no hit)", fallbackHeight);

        EditorGUILayout.Space();
        GUI.backgroundColor = painting ? Color.green : Color.white;
        if (GUILayout.Button(painting ? "Painting: ON" : "Painting: OFF", GUILayout.Height(30)))
        {
            painting = !painting;
            SceneView.RepaintAll();
        }
        GUI.backgroundColor = Color.white;

        if (field == null)
        {
            EditorGUILayout.HelpBox("No GrassField in scene: one is created on your first stroke.", MessageType.Warning);
        }
        else
        {
            EditorGUILayout.LabelField("Instances", field.instances.Count.ToString());
            if (GUILayout.Button("Clear All"))
            {
                Undo.RegisterCompleteObjectUndo(field, "Clear Grass");
                field.instances.Clear();
                field.MarkDirty();
            }
        }

        EditorGUILayout.HelpBox("Hold LMB = paint\nShift + LMB = erase\n[ / ] = brush size\nAlt + LMB = orbit camera\nPrefabs & weights: edit on the GrassField component.", MessageType.Info);
    }

    private static GrassField CreateField(bool topDown)
    {
        var go = new GameObject("GrassField");
        Undo.RegisterCreatedObjectUndo(go, "Create Grass Field");
        var newField = go.AddComponent<GrassField>();
        foreach (var (path, weight) in DefaultPrototypes)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + path);
            if (prefab != null) newField.prototypes.Add(new GrassField.Prototype { prefab = prefab, weight = weight });
        }
        ApplyOrientation(newField, topDown);
        return newField;
    }

    private void MatchBrushToScale()
    {
        float s = field != null ? field.globalScale : 1f;
        spacing = 0.6f * s;
        brushRadius = 3f * s;
    }

    private static void ApplyOrientation(GrassField target, bool topDown)
    {
        Transform t = target.transform;
        if (topDown)
        {
            // Local Y (blade up) -> world -Z (toward camera), local XZ -> world XY.
            t.SetPositionAndRotation(new Vector3(t.position.x, t.position.y, TopDownDepth), Quaternion.Euler(-90f, 0f, 0f));
            target.instanceTilt = TopDownTilt;
            target.globalScale = TopDownScale;
            target.castShadows = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        else
        {
            t.rotation = Quaternion.identity;
            target.instanceTilt = Vector3.zero;
            target.globalScale = 1f;
        }
        target.MarkDirty();
        EditorUtility.SetDirty(target);
    }

    private void OnSceneGUI(SceneView view)
    {
        if (!painting) return;
        if (field == null)
        {
            field = FindObjectOfType<GrassField>();
            if (field != null) Repaint();
        }

        Event e = Event.current;
        int controlId = GUIUtility.GetControlID(FocusType.Passive);
        if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(controlId);

        if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.LeftBracket || e.keyCode == KeyCode.RightBracket))
        {
            brushRadius = Mathf.Clamp(brushRadius * (e.keyCode == KeyCode.RightBracket ? 1.15f : 1f / 1.15f), 0.05f, 30f);
            Repaint();
            e.Use();
        }

        if (!TryGetGroundPoint(HandleUtility.GUIPointToWorldRay(e.mousePosition), out Vector3 center)) return;

        bool erase = e.shift;
        Handles.color = erase ? Color.red : Color.green;
        Handles.DrawWireDisc(center, field != null ? field.transform.up : Vector3.up, brushRadius);
        if (e.type == EventType.MouseMove) view.Repaint();

        if (e.button != 0 || e.alt) return;

        switch (e.type)
        {
            case EventType.MouseDown:
                if (field == null)
                {
                    field = CreateField(topDown2D);
                    Repaint();
                    if (!TryGetGroundPoint(HandleUtility.GUIPointToWorldRay(e.mousePosition), out center)) return;
                }
                Undo.RegisterCompleteObjectUndo(field, erase ? "Erase Grass" : "Paint Grass");
                RebuildGrid();
                Stroke(center, erase);
                GUIUtility.hotControl = controlId;
                e.Use();
                break;
            case EventType.MouseDrag when GUIUtility.hotControl == controlId:
                Stroke(center, erase);
                e.Use();
                break;
            case EventType.MouseUp when GUIUtility.hotControl == controlId:
                GUIUtility.hotControl = 0;
                Repaint();
                e.Use();
                break;
        }
    }

    private void Stroke(Vector3 center, bool erase)
    {
        if (erase) Erase(center);
        else Paint(center);

        field.MarkDirty();
        EditorUtility.SetDirty(field);
        SceneView.RepaintAll();
    }

    private void Paint(Vector3 center)
    {
        float totalWeight = 0f;
        foreach (var p in field.prototypes)
            if (p.prefab != null) totalWeight += p.weight;
        if (totalWeight <= 0f) return;

        float area = Mathf.PI * brushRadius * brushRadius;
        int attempts = Mathf.Clamp(Mathf.CeilToInt(area / (spacing * spacing) * strength), 1, 300);

        Transform t = field.transform;
        Vector3 localCenter = t.InverseTransformPoint(center);

        for (int i = 0; i < attempts; i++)
        {
            Vector2 offset = Random.insideUnitCircle * brushRadius;
            Vector3 local = localCenter + new Vector3(offset.x, 0f, offset.y);
            Vector3 world = t.TransformPoint(local);
            if (Physics.Raycast(world + t.up * 50f, -t.up, out RaycastHit hit, 200f, groundMask))
                local = t.InverseTransformPoint(hit.point);

            if (IsOccupied(local)) continue;

            int protoIndex = PickPrototype(totalWeight);
            var proto = field.prototypes[protoIndex];
            field.instances.Add(new GrassField.Instance
            {
                position = local,
                rotationY = Random.Range(0f, 360f),
                scale = Random.Range(proto.scaleRange.x, proto.scaleRange.y),
                prototype = protoIndex
            });
            AddToGrid(field.instances.Count - 1, local);
        }
    }

    private int PickPrototype(float totalWeight)
    {
        float roll = Random.value * totalWeight;
        for (int i = 0; i < field.prototypes.Count; i++)
        {
            var p = field.prototypes[i];
            if (p.prefab == null) continue;
            roll -= p.weight;
            if (roll <= 0f) return i;
        }
        return field.prototypes.Count - 1;
    }

    private void Erase(Vector3 center)
    {
        Vector3 local = field.transform.InverseTransformPoint(center);
        float sqr = brushRadius * brushRadius;
        int before = field.instances.Count;
        field.instances.RemoveAll(inst => SqrDistanceXZ(inst.position, local) <= sqr);
        if (field.instances.Count != before) RebuildGrid();
    }

    private bool IsOccupied(Vector3 local)
    {
        Vector2Int c = Cell(local);
        float sqr = spacing * spacing;
        for (int x = -1; x <= 1; x++)
        for (int y = -1; y <= 1; y++)
        {
            if (!grid.TryGetValue(new Vector2Int(c.x + x, c.y + y), out var list)) continue;
            foreach (int index in list)
                if (SqrDistanceXZ(field.instances[index].position, local) < sqr) return true;
        }
        return false;
    }

    private void RebuildGrid()
    {
        grid.Clear();
        for (int i = 0; i < field.instances.Count; i++) AddToGrid(i, field.instances[i].position);
    }

    private void AddToGrid(int index, Vector3 local)
    {
        Vector2Int c = Cell(local);
        if (!grid.TryGetValue(c, out var list)) grid[c] = list = new List<int>();
        list.Add(index);
    }

    private Vector2Int Cell(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x / spacing), Mathf.FloorToInt(p.z / spacing));

    private static float SqrDistanceXZ(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return dx * dx + dz * dz;
    }

    private bool TryGetGroundPoint(Ray ray, out Vector3 point)
    {
        if (Physics.Raycast(ray, out RaycastHit hit, 10000f, groundMask))
        {
            point = hit.point;
            return true;
        }

        var plane = field != null
            ? new Plane(field.transform.up, field.transform.position + field.transform.up * fallbackHeight)
            : new Plane(Vector3.up, new Vector3(0f, fallbackHeight, 0f));
        if (plane.Raycast(ray, out float enter))
        {
            point = ray.GetPoint(enter);
            return true;
        }

        point = default;
        return false;
    }

    private static LayerMask LayerMaskField(string label, LayerMask mask)
    {
        var layers = UnityEditorInternal.InternalEditorUtility.layers;
        int fieldMask = 0;
        for (int i = 0; i < layers.Length; i++)
            if ((mask.value & (1 << LayerMask.NameToLayer(layers[i]))) != 0) fieldMask |= 1 << i;

        fieldMask = EditorGUILayout.MaskField(label, fieldMask, layers);

        int result = 0;
        for (int i = 0; i < layers.Length; i++)
            if ((fieldMask & (1 << i)) != 0) result |= 1 << LayerMask.NameToLayer(layers[i]);
        return result;
    }
}
