using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Draws a circular ring split into configurable segments with a small gap between
/// each segment. It uses a UI mesh, so it does not require a separate sprite for
/// every possible segment count.
/// </summary>
[ExecuteAlways]
[AddComponentMenu("UI/Segmented Ring Graphic")]
public sealed class SegmentedRingGraphic : MaskableGraphic
{
    [Min(1)]
    [Tooltip("Number of visible sections around the ring.")]
    public int segmentCount = 3;

    [Min(0f)]
    [Tooltip("Outer radius of the ring in local UI units.")]
    public float radius = 90f;

    [Min(0f)]
    [Tooltip("Thickness of the ring in local UI units.")]
    public float thickness = 8f;

    [Min(0f)]
    [Tooltip("Empty angular space between neighbouring sections.")]
    public float gapAngle = 6f;

    [Tooltip("Angle of the centre of the first section. 90 degrees is at the top.")]
    public float startAngle = 90f;

    [Tooltip("Reverse the direction in which the sections are placed.")]
    public bool clockwise;

    [Min(0)]
    [Tooltip("How many sections use Active Segment Color. Set to Segment Count to fill the ring.")]
    public int filledSegments = 3;

    [Tooltip("Color used by filled sections.")]
    public Color activeSegmentColor = new Color(1f, 0.83f, 0.1f, 1f);

    [Tooltip("Color used by sections above Filled Segments.")]
    public Color inactiveSegmentColor = new Color(1f, 0.83f, 0.1f, 0.2f);

    protected override void OnPopulateMesh(VertexHelper vertexHelper)
    {
        vertexHelper.Clear();

        int count = Mathf.Max(1, segmentCount);
        float outerRadius = Mathf.Max(0f, radius);
        float innerRadius = Mathf.Max(0f, outerRadius - Mathf.Max(0f, thickness));
        if (outerRadius <= 0f || outerRadius <= innerRadius)
        {
            return;
        }

        float sectorAngle = 360f / count;
        float safeGap = Mathf.Clamp(gapAngle, 0f, Mathf.Max(0f, sectorAngle - 0.01f));
        float visibleAngle = sectorAngle - safeGap;
        float direction = clockwise ? -1f : 1f;
        int activeCount = Mathf.Clamp(filledSegments, 0, count);

        for (int sectionIndex = 0; sectionIndex < count; sectionIndex++)
        {
            float sectionCenter = startAngle + direction * sectorAngle * sectionIndex;
            float sectionStart = sectionCenter - direction * visibleAngle * 0.5f;
            int arcSteps = Mathf.Max(2, Mathf.CeilToInt(visibleAngle / 8f));
            Color sectionColor = sectionIndex < activeCount
                ? activeSegmentColor
                : inactiveSegmentColor;

            for (int step = 0; step < arcSteps; step++)
            {
                float t0 = step / (float)arcSteps;
                float t1 = (step + 1) / (float)arcSteps;
                float angle0 = (sectionStart + direction * visibleAngle * t0) * Mathf.Deg2Rad;
                float angle1 = (sectionStart + direction * visibleAngle * t1) * Mathf.Deg2Rad;

                Vector2 outer0 = PointOnCircle(outerRadius, angle0);
                Vector2 outer1 = PointOnCircle(outerRadius, angle1);
                Vector2 inner1 = PointOnCircle(innerRadius, angle1);
                Vector2 inner0 = PointOnCircle(innerRadius, angle0);
                AddQuad(vertexHelper, outer0, outer1, inner1, inner0, sectionColor);
            }
        }
    }

    protected override void OnValidate()
    {
        base.OnValidate();
        segmentCount = Mathf.Max(1, segmentCount);
        radius = Mathf.Max(0f, radius);
        thickness = Mathf.Max(0f, thickness);
        gapAngle = Mathf.Max(0f, gapAngle);
        filledSegments = Mathf.Clamp(filledSegments, 0, segmentCount);
        SetVerticesDirty();
    }

    protected override void OnRectTransformDimensionsChange()
    {
        base.OnRectTransformDimensionsChange();
        SetVerticesDirty();
    }

    public void SetSegmentCount(int count)
    {
        segmentCount = Mathf.Max(1, count);
        filledSegments = Mathf.Clamp(filledSegments, 0, segmentCount);
        SetVerticesDirty();
    }

    public void SetFilledSegments(int count)
    {
        filledSegments = Mathf.Clamp(count, 0, Mathf.Max(1, segmentCount));
        SetVerticesDirty();
    }

    private static Vector2 PointOnCircle(float circleRadius, float angleInRadians)
    {
        return new Vector2(Mathf.Cos(angleInRadians), Mathf.Sin(angleInRadians)) * circleRadius;
    }

    private static void AddQuad(
        VertexHelper vertexHelper,
        Vector2 outer0,
        Vector2 outer1,
        Vector2 inner1,
        Vector2 inner0,
        Color color)
    {
        int vertexIndex = vertexHelper.currentVertCount;
        UIVertex vertex = UIVertex.simpleVert;
        vertex.color = color;

        vertex.position = outer0;
        vertexHelper.AddVert(vertex);
        vertex.position = outer1;
        vertexHelper.AddVert(vertex);
        vertex.position = inner1;
        vertexHelper.AddVert(vertex);
        vertex.position = inner0;
        vertexHelper.AddVert(vertex);

        vertexHelper.AddTriangle(vertexIndex, vertexIndex + 1, vertexIndex + 2);
        vertexHelper.AddTriangle(vertexIndex + 2, vertexIndex + 3, vertexIndex);
    }
}
