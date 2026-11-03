using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// Screen shake for the local view: a decaying random offset added to the main camera after Cinemachine placed it
    /// (late execution order), so the follow itself is untouched. Presentation only.
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public sealed class CameraShake : MonoBehaviour
    {
        private static CameraShake _instance;

        private float _amplitude;
        private float _duration;
        private float _startTime;

        /// <summary>Shakes by up to <paramref name="amplitude"/> world units for <paramref name="duration"/> seconds.
        /// A weaker shake never cuts a stronger one short.</summary>
        public static void Shake(float amplitude, float duration)
        {
            Camera camera = Camera.main;
            if (camera == null || amplitude <= 0f || duration <= 0f)
                return;

            if (_instance == null || _instance.gameObject != camera.gameObject)
            {
                _instance = camera.GetComponent<CameraShake>();
                if (_instance == null)
                    _instance = camera.gameObject.AddComponent<CameraShake>();
            }

            float remaining = _instance.Remaining();
            if (amplitude * Mathf.Max(duration, 0.01f) < remaining)
                return;

            _instance._amplitude = amplitude;
            _instance._duration = duration;
            _instance._startTime = Time.unscaledTime;
        }

        private float Remaining()
        {
            float t = _duration > 0f ? (Time.unscaledTime - _startTime) / _duration : 1f;
            return t >= 1f ? 0f : _amplitude * (1f - t) * _duration;
        }

        private void LateUpdate()
        {
            if (_duration <= 0f)
                return;

            float t = (Time.unscaledTime - _startTime) / _duration;
            if (t >= 1f)
            {
                _duration = 0f;
                return;
            }

            float strength = _amplitude * (1f - t) * (1f - t);
            transform.position += (Vector3)(Random.insideUnitCircle * strength);
        }
    }
}
