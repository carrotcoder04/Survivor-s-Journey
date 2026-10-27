using UnityEngine;
using UnityEngine.UI;

namespace Gameplay.UI
{
    /// <summary>
    /// Short flashes on a skill button: a bright pop with a scale punch when the skill levels up,
    /// and a quick flash when its cooldown finishes. Runs on unscaled time.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SkillButtonFeedback : MonoBehaviour
    {
        [Tooltip("White overlay faded in and out (its alpha is driven here).")]
        [SerializeField] private Graphic flash;
        [SerializeField] private RectTransform punchTarget;
        [SerializeField, Min(0.01f)] private float levelUpSeconds = 0.25f;
        [SerializeField, Min(1f)] private float levelUpScale = 1.15f;
        [SerializeField, Min(0.01f)] private float readySeconds = 0.2f;
        [SerializeField, Range(0f, 1f)] private float readyAlpha = 0.6f;

        private float _elapsed;
        private float _duration;
        private float _peakAlpha;
        private float _peakScale = 1f;

        private void Awake()
        {
            SetFlashAlpha(0f);
        }

        private void OnDisable()
        {
            _duration = 0f;
            SetFlashAlpha(0f);
            if (punchTarget != null)
                punchTarget.localScale = Vector3.one;
        }

        public void PlayLevelUp()
        {
            Play(levelUpSeconds, 1f, levelUpScale);
        }

        public void PlayReady()
        {
            Play(readySeconds, readyAlpha, 1f);
        }

        private void Play(float duration, float peakAlpha, float peakScale)
        {
            _elapsed = 0f;
            _duration = duration;
            _peakAlpha = peakAlpha;
            _peakScale = peakScale;
        }

        private void Update()
        {
            if (_duration <= 0f)
                return;

            _elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(_elapsed / _duration);
            // Rises to the peak at the first third, then eases back.
            float pulse = t < 1f / 3f ? t * 3f : 1f - (t - 1f / 3f) * 1.5f;
            SetFlashAlpha(_peakAlpha * pulse);
            if (punchTarget != null)
                punchTarget.localScale = Vector3.one * Mathf.Lerp(1f, _peakScale, pulse);

            if (t >= 1f)
                _duration = 0f;
        }

        private void SetFlashAlpha(float alpha)
        {
            if (flash == null)
                return;

            Color color = flash.color;
            color.a = alpha;
            flash.color = color;
        }
    }
}
