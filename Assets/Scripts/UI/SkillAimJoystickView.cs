using UnityEngine;

namespace Gameplay.UI
{
    /// <summary>
    /// Drag-to-aim joystick drawn on a skill button: a ring centred on the button and a knob that
    /// follows the finger, kept inside the ring. Pure presentation; the button sends the aim input.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SkillAimJoystickView : MonoBehaviour
    {
        [SerializeField] private RectTransform ring;
        [SerializeField] private RectTransform knob;

        private void Awake()
        {
            Hide();
        }

        /// <param name="offset">Finger offset from the button centre, in canvas units.</param>
        /// <param name="radius">Ring radius in canvas units (the drag length of a full aim).</param>
        public void Show(Vector2 offset, float radius)
        {
            if (ring != null)
            {
                ring.sizeDelta = Vector2.one * (radius * 2f);
                SetActive(ring.gameObject, true);
            }

            if (knob != null)
            {
                knob.anchoredPosition = Vector2.ClampMagnitude(offset, radius);
                SetActive(knob.gameObject, true);
            }
        }

        public void Hide()
        {
            if (ring != null)
                SetActive(ring.gameObject, false);
            if (knob != null)
                SetActive(knob.gameObject, false);
        }

        private static void SetActive(GameObject target, bool active)
        {
            if (target.activeSelf != active)
                target.SetActive(active);
        }
    }
}
