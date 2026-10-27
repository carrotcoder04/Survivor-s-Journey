using Network.Photon;
using UnityEngine;
using UnityEngine.UI;

namespace Gameplay.UI
{
    /// <summary>
    /// The "X" shown while the local player aims a skill. A skill button released over it cancels the
    /// aim instead of casting (see SkillButtonView). Keep this component on an always-active object;
    /// only <see cref="visualRoot"/> is shown and hidden.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CancelAimZone : MonoBehaviour
    {
        [Tooltip("Hit area for the release check; defaults to this object's RectTransform.")]
        [SerializeField] private RectTransform hitArea;
        [SerializeField] private GameObject visualRoot;
        [SerializeField] private Graphic highlightGraphic;
        [SerializeField] private Color normalColor = new Color(1f, 1f, 1f, 0.75f);
        [SerializeField] private Color highlightColor = new Color(1f, 0.35f, 0.35f, 1f);

        public static CancelAimZone Active { get; private set; }

        public bool IsVisible => visualRoot == null || visualRoot.activeInHierarchy;

        private void Awake()
        {
            if (hitArea == null)
                hitArea = transform as RectTransform;
            SetVisible(false);
        }

        private void OnEnable()
        {
            Active = this;
        }

        private void OnDisable()
        {
            if (Active == this)
                Active = null;
        }

        private void LateUpdate()
        {
            PlayerCombat combat = PlayerCombat.FindLocal();
            bool visible = combat != null && combat.AimingSlot >= 0;
            SetVisible(visible);
            if (!visible)
                SetHighlighted(false);
        }

        public bool Contains(Vector2 screenPoint, Camera eventCamera)
        {
            return IsVisible
                && hitArea != null
                && RectTransformUtility.RectangleContainsScreenPoint(hitArea, screenPoint, eventCamera);
        }

        public void SetHighlighted(bool highlighted)
        {
            if (highlightGraphic != null)
                highlightGraphic.color = highlighted ? highlightColor : normalColor;
        }

        private void SetVisible(bool visible)
        {
            if (visualRoot != null && visualRoot.activeSelf != visible)
                visualRoot.SetActive(visible);
        }
    }
}
