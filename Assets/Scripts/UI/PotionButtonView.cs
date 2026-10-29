using Gameplay.Combat;
using Network.Photon;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gameplay.UI
{
    /// <summary>
    /// HUD button for one potion kind: shows the local player's replicated count and cooldown, and only sends
    /// input while pressed (the server decides whether a potion is drunk). Empty stock dims the icon.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PotionButtonView : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        [SerializeField] private PotionKind kind = PotionKind.Health;
        [SerializeField] private Image icon;
        [SerializeField] private Text countText;
        [Tooltip("Filled (radial) image shown over the button while the potion is cooling down.")]
        [SerializeField] private Image cooldownOverlay;
        [SerializeField] private Color emptyTint = new Color(0.4f, 0.4f, 0.4f, 1f);

        private bool _held;
        private int _shownCount = -1;

        private PlayerInputButton Button => kind == PotionKind.Health
            ? PlayerInputButton.UseHealthPotion
            : PlayerInputButton.UseManaPotion;

        public void Configure(PotionKind potionKind, Image iconImage, Text count, Image overlay)
        {
            kind = potionKind;
            icon = iconImage;
            countText = count;
            cooldownOverlay = overlay;
        }

        private void Update()
        {
            PlayerPotions potions = PlayerPotions.FindLocal();
            int count = potions != null ? potions.GetCount(kind) : 0;
            float fill = potions != null ? PotionRules.CooldownFill(potions.GetCooldownRemaining(kind), potions.CooldownDuration) : 0f;

            if (count != _shownCount)
            {
                _shownCount = count;
                if (countText != null)
                    countText.text = count.ToString();
                if (icon != null)
                    icon.color = count > 0 ? Color.white : emptyTint;
            }

            if (cooldownOverlay != null)
            {
                cooldownOverlay.fillAmount = fill;
                cooldownOverlay.enabled = fill > 0f;
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            SetHeld(true);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            SetHeld(false);
        }

        private void OnDisable()
        {
            SetHeld(false);
        }

        private void SetHeld(bool held)
        {
            if (_held == held)
                return;

            _held = held;
            FusionInputCollector.SetUiHeld(Button, held);
        }
    }
}
