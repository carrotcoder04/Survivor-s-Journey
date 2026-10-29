using UnityEngine;

namespace Gameplay
{
    public class CameraFollow : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private float smoothTime = 0.15f;
        [Tooltip("Giữ khung hình camera (orthographic) trong Bounds, ví dụ không lộ ra ngoài map Home.")]
        [SerializeField] private bool clampToBounds;
        [SerializeField] private Rect bounds = new Rect(-10f, -10f, 20f, 20f);
        private Vector3 _velocity;
        private Camera _camera;

        public void SetTarget(Transform newTarget)
        {
            target = newTarget;
        }

        /// <summary>Đặt camera ngay tại mục tiêu, không trượt từ chỗ cũ tới.</summary>
        public void SnapToTarget()
        {
            if (target == null) return;
            _velocity = Vector3.zero;
            transform.position = Clamp(new Vector3(target.position.x, target.position.y, transform.position.z));
        }

        private void LateUpdate()
        {
            if (target == null) return;
            Vector3 targetPos = Clamp(new Vector3(target.position.x, target.position.y, transform.position.z));
            transform.position = Vector3.SmoothDamp(transform.position, targetPos, ref _velocity, smoothTime);
        }

        private Vector3 Clamp(Vector3 position)
        {
            if (!clampToBounds) return position;
            if (_camera == null) _camera = GetComponent<Camera>();
            if (_camera == null || !_camera.orthographic) return position;

            float halfHeight = _camera.orthographicSize;
            float halfWidth = halfHeight * _camera.aspect;
            position.x = bounds.width > halfWidth * 2f
                ? Mathf.Clamp(position.x, bounds.xMin + halfWidth, bounds.xMax - halfWidth)
                : bounds.center.x;
            position.y = bounds.height > halfHeight * 2f
                ? Mathf.Clamp(position.y, bounds.yMin + halfHeight, bounds.yMax - halfHeight)
                : bounds.center.y;
            return position;
        }
    }
}
