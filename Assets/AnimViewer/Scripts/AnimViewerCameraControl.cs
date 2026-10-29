using UnityEngine;
using UnityEngine.EventSystems;

namespace AnimViewer
{
    /// <summary>
    /// Orthographic framing plus pinch-zoom / one-finger pan (mouse wheel / left drag in the Editor).
    /// Gestures that start on UI are ignored.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class AnimViewerCameraControl : MonoBehaviour
    {
        private const float FramePadding = 1.3f;
        private const float MinZoom = 0.1f;
        private const float MaxZoom = 5f;
        private const float WheelZoomStep = 0.1f;

        private Camera _camera;
        private Vector3 _resetPosition;
        private float _resetSize = 5f;
        private bool _dragging;
        private Vector3 _lastPointerWorld;
        private bool _gestureBlocked;

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _camera.orthographic = true;
            _resetPosition = transform.position;
            _resetSize = _camera.orthographicSize;
        }

        public void Frame(Bounds bounds)
        {
            float size = Mathf.Max(bounds.extents.y, bounds.extents.x / Mathf.Max(_camera.aspect, 0.01f)) * FramePadding;
            _resetSize = Mathf.Max(size, 0.1f);
            _resetPosition = new Vector3(bounds.center.x, bounds.center.y, transform.position.z);
            ResetView();
        }

        public void ResetView()
        {
            transform.position = _resetPosition;
            _camera.orthographicSize = _resetSize;
            _dragging = false;
        }

        private void Update()
        {
            if (Input.touchSupported && Input.touchCount > 0)
                HandleTouches();
            else
                HandleMouse();
        }

        private void HandleTouches()
        {
            if (Input.touchCount == 1)
            {
                Touch touch = Input.GetTouch(0);
                if (touch.phase == TouchPhase.Began)
                    _gestureBlocked = IsOverUi(touch.fingerId);
                if (_gestureBlocked)
                    return;

                if (touch.phase == TouchPhase.Moved)
                    Pan(touch.position - touch.deltaPosition, touch.position);
                return;
            }

            Touch a = Input.GetTouch(0);
            Touch b = Input.GetTouch(1);
            if (b.phase == TouchPhase.Began)
                _gestureBlocked = IsOverUi(a.fingerId) || IsOverUi(b.fingerId);
            if (_gestureBlocked)
                return;

            float previous = ((a.position - a.deltaPosition) - (b.position - b.deltaPosition)).magnitude;
            float current = (a.position - b.position).magnitude;
            if (previous > 1f && current > 1f)
                SetSize(_camera.orthographicSize * previous / current);
        }

        private void HandleMouse()
        {
            if (Input.GetMouseButtonDown(0))
            {
                _dragging = !IsOverUi(-1);
                _lastPointerWorld = _camera.ScreenToWorldPoint(Input.mousePosition);
            }
            if (Input.GetMouseButtonUp(0))
                _dragging = false;

            if (_dragging)
            {
                Vector3 now = _camera.ScreenToWorldPoint(Input.mousePosition);
                transform.position += _lastPointerWorld - now;
                _lastPointerWorld = _camera.ScreenToWorldPoint(Input.mousePosition);
            }

            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.01f && !IsOverUi(-1))
                SetSize(_camera.orthographicSize * (1f - wheel * WheelZoomStep));
        }

        private void Pan(Vector2 fromScreen, Vector2 toScreen)
        {
            Vector3 from = _camera.ScreenToWorldPoint(fromScreen);
            Vector3 to = _camera.ScreenToWorldPoint(toScreen);
            transform.position += from - to;
        }

        private void SetSize(float size)
        {
            _camera.orthographicSize = Mathf.Clamp(size, _resetSize * MinZoom, _resetSize * MaxZoom);
        }

        private static bool IsOverUi(int pointerId)
        {
            EventSystem events = EventSystem.current;
            return events != null && events.IsPointerOverGameObject(pointerId);
        }
    }
}
