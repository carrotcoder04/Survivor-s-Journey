using Gameplay.Progression;
using Network.Photon;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gameplay.UI
{
    /// <summary>
    /// Binds one existing SkillButton / BasicAttackButton prefab instance to the local player's
    /// replicated combat state: unlock, level ring (1-4), mana cost and real cooldown. Pressing only
    /// sends input (held while the pointer is down, for channeled skills); the "+" button only
    /// requests a level-up option the server already offered.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SkillButtonView : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
    {
        [Tooltip("0 = basic attack, 1..4 = Skill 1..4")]
        [SerializeField, Range(0, 4)] private int combatSlot = 1;
        [SerializeField] private Button button;
        [SerializeField] private Image icon;
        [SerializeField] private Text cooldownText;
        [SerializeField] private Text label;
        [SerializeField] private SegmentedRingGraphic levelRing;
        [SerializeField] private Button upgradeButton;
        [Tooltip("Drag length (canvas units) that reaches the full aim distance of ground-target skills.")]
        [SerializeField, Min(1f)] private float aimDragRadius = 150f;

        private static readonly Color LockedTint = new Color(0.35f, 0.35f, 0.35f, 1f);
        // Screen pixels the pointer must leave the button center before the drag counts as aiming.
        private const float AimDeadZonePixels = 20f;

        private static readonly Color NoManaTint = new Color(0.45f, 0.55f, 1f, 1f);

        private int _renderedLevel = -1;
        private int _upgradeOptionIndex = -1;
        private bool _held;

        public int CombatSlot => combatSlot;

        public void Configure(int slot)
        {
            combatSlot = Mathf.Clamp(slot, 0, PlayerCombat.SlotCount - 1);
            _renderedLevel = -1;
        }

        private void Awake()
        {
            if (button == null)
                button = GetComponent<Button>();
            upgradeButton?.onClick.AddListener(HandleUpgradeClicked);
            if (upgradeButton != null)
                upgradeButton.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            upgradeButton?.onClick.RemoveListener(HandleUpgradeClicked);
        }

        private void LateUpdate()
        {
            PlayerProgression local = PlayerProgression.FindLocal();
            PlayerCombat combat = local != null && local.Controller != null
                ? local.Controller.GetComponentInChildren<PlayerCombat>(true)
                : null;
            if (combat == null)
            {
                SetCooldownText(string.Empty);
                return;
            }

            SkillDefinition skill = combat.GetSkill(combatSlot);
            int level = combat.GetSkillLevel(combatSlot);
            bool unlocked = skill != null && level > 0;

            if (icon != null)
            {
                if (skill != null && skill.Icon != null)
                    icon.sprite = skill.Icon;
                bool hasMana = local.Controller.Vitals == null || skill == null
                    || local.Controller.Vitals.CurrentMana >= CharacterSkillCaster.GetManaCost(skill);
                icon.color = !unlocked ? LockedTint : hasMana ? Color.white : NoManaTint;
            }

            if (button != null)
                button.interactable = unlocked;

            float cooldown = unlocked ? combat.GetCooldownRemaining(combatSlot) : 0f;
            SetCooldownText(!unlocked ? string.Empty : cooldown > 0.05f ? Mathf.CeilToInt(cooldown).ToString() : string.Empty);

            if (levelRing != null && level != _renderedLevel)
            {
                levelRing.filledSegments = Mathf.Max(0, level);
                levelRing.SetVerticesDirty();
            }

            if (label != null && level != _renderedLevel)
            {
                string name = skill != null ? skill.DisplayName : "-";
                label.text = combatSlot == PlayerCombat.BasicAttackSlot
                    ? name
                    : unlocked ? $"{name} Lv{level}" : $"{name} (khóa)";
            }

            _renderedLevel = level;
            UpdateUpgradeButton(local);
        }

        /// <summary>Shows "+" when the server offered an unlock/upgrade for this skill in the current choice.</summary>
        private void UpdateUpgradeButton(PlayerProgression local)
        {
            if (upgradeButton == null)
                return;

            _upgradeOptionIndex = -1;
            if (combatSlot > 0 && local.IsAwaitingChoice)
            {
                for (int index = 0; index < local.OfferCount; index++)
                {
                    LevelUpOption option = local.GetOffer(index);
                    bool isSkillOption = option.Kind == LevelUpOptionKind.UnlockSkill
                        || option.Kind == LevelUpOptionKind.UpgradeSkill;
                    if (isSkillOption && option.Index == combatSlot - 1)
                    {
                        _upgradeOptionIndex = index;
                        break;
                    }
                }
            }

            bool visible = _upgradeOptionIndex >= 0;
            if (upgradeButton.gameObject.activeSelf != visible)
                upgradeButton.gameObject.SetActive(visible);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (button != null && !button.IsInteractable())
                return;

            SetHeld(true);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            SetHeld(false);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_held)
                return;

            Vector2 center = RectTransformUtility.WorldToScreenPoint(eventData.pressEventCamera, transform.position);
            Vector2 offset = eventData.position - center;
            Canvas canvas = GetComponentInParent<Canvas>();
            float dragRadius = aimDragRadius * (canvas != null ? canvas.rootCanvas.scaleFactor : 1f);
            FusionInputCollector.SetUiAim(offset.sqrMagnitude > AimDeadZonePixels * AimDeadZonePixels
                ? offset / dragRadius
                : Vector2.zero);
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
            FusionInputCollector.SetUiHeld((PlayerInputButton)combatSlot, held);
            if (!held)
                FusionInputCollector.SetUiAim(Vector2.zero);
        }

        private void HandleUpgradeClicked()
        {
            if (_upgradeOptionIndex >= 0)
                PlayerProgression.FindLocal()?.RequestChoice(_upgradeOptionIndex);
        }

        private void SetCooldownText(string value)
        {
            if (cooldownText != null && cooldownText.text != value)
                cooldownText.text = value;
        }
    }
}
