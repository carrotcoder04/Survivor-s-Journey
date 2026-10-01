using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Positions active UI children on a circle or an arc around this object's pivot.
/// Adding, removing, or enabling/disabling a child automatically rebuilds the layout.
/// </summary>
[ExecuteAlways]
[AddComponentMenu("Layout/Circle Layout Group")]
public sealed class CircleLayoutGroup : LayoutGroup
{
    [Tooltip("Distance from the centre of this layout to each child.")]
    [Min(0f)]
    public float radius = 190f;

    [Tooltip("Angle of the first child. 90 degrees places it above the centre.")]
    public float startAngle = 90f;

    [Tooltip("Angle covered by the children when Use Full Circle is disabled.")]
    [Min(0f)]
    public float arc = 135f;

    [Tooltip("When enabled, children are distributed around all 360 degrees.")]
    public bool useFullCircle;

    [Tooltip("Reverse the direction in which children are placed.")]
    public bool clockwise;

    [Tooltip("Rotate each child to follow the circle tangent. Usually disabled for skill buttons.")]
    public bool rotateChildren;

    protected override void OnEnable()
    {
        base.OnEnable();
        SetDirty();
    }

    protected override void OnTransformChildrenChanged()
    {
        base.OnTransformChildrenChanged();
        SetDirty();
    }

    protected override void OnRectTransformDimensionsChange()
    {
        base.OnRectTransformDimensionsChange();
        SetDirty();
    }

    protected override void OnDidApplyAnimationProperties()
    {
        base.OnDidApplyAnimationProperties();
        SetDirty();
    }

    protected override void OnValidate()
    {
        base.OnValidate();
        radius = Mathf.Max(0f, radius);
        arc = Mathf.Max(0f, arc);
        SetDirty();
    }

    public override void CalculateLayoutInputHorizontal()
    {
        base.CalculateLayoutInputHorizontal();
        SetLayoutInputForAxis(0f, 0f, -1f, 0);
    }

    public override void CalculateLayoutInputVertical()
    {
        SetLayoutInputForAxis(0f, 0f, -1f, 1);
    }

    public override void SetLayoutHorizontal()
    {
        ArrangeChildren();
    }

    public override void SetLayoutVertical()
    {
        // The position is two-dimensional, so horizontal layout is enough to place it.
        // Running it again here keeps the group correct when Unity rebuilds only the
        // vertical part of the layout system.
        ArrangeChildren();
    }

    /// <summary>
    /// Requests a rebuild and immediately applies it when called from editor tooling.
    /// Runtime callers can simply add/remove children; the layout system will rebuild it.
    /// </summary>
    public void RefreshLayout()
    {
        SetDirty();
        if (isActiveAndEnabled)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(rectTransform);
        }
    }

    private void ArrangeChildren()
    {
        int childCount = rectChildren.Count;
        if (childCount == 0)
        {
            return;
        }

        for (int index = 0; index < childCount; index++)
        {
            RectTransform child = rectChildren[index];

            // A circular layout is relative to the centre of its parent. Explicitly
            // centring the anchors makes it work with prefabs using any anchor setup.
            child.anchorMin = new Vector2(0.5f, 0.5f);
            child.anchorMax = new Vector2(0.5f, 0.5f);

            float childAngle = GetChildAngle(index, childCount);
            float angleInRadians = childAngle * Mathf.Deg2Rad;
            child.anchoredPosition = new Vector2(Mathf.Cos(angleInRadians), Mathf.Sin(angleInRadians)) * radius;
            child.localRotation = rotateChildren
                ? Quaternion.Euler(0f, 0f, childAngle + 90f)
                : Quaternion.identity;
        }
    }

    private float GetChildAngle(int index, int childCount)
    {
        if (childCount <= 1)
        {
            // One item is centred on an arc. For a full circle, startAngle is the
            // most useful and predictable position.
            return useFullCircle ? startAngle : startAngle + arc * 0.5f;
        }

        float angleStep = useFullCircle ? 360f / childCount : arc / (childCount - 1);
        float direction = clockwise ? -1f : 1f;
        return startAngle + direction * angleStep * index;
    }
}
