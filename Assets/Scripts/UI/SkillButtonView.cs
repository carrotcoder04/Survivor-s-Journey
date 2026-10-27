using Gameplay.Combat;
using Network.Photon;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gameplay.UI
{
    /// <summary>
    /// Binds one SkillButton / BasicAttackButton prefab instance to the local player's replicated combat
    /// state: unlock, level ring (1-4), "+" when a skill point can be spent, cooldown, mana and the
    /// blocked state while the player is dead. Pressing only sends input (held while the pointer is
    /// down); dragging aims (<see cref="SkillAimJoystickView"/>) and releasing over the
    /// <see cref="CancelAimZone"/> cancels instead of casting. Optional parts may be left empty.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SkillButtonView : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
    {
        [Tooltip("0 = basic attack, 1..4 = Skill 1..4")]
        [SerializeField, Range(0, 4)] private int combatSlot = 1;
        [SerializeField] private Button button;
        [SerializeField] private Image icon;
        [SerializeField] private Text cooldownText;
        [Tooltip("Radial-filled dark overlay showing the remaining cooldown.")]
        [SerializeField] private Image cooldownOverlay;
        [Tooltip("Skill name, shown while the skill is locked (never for the basic attack).")]
        [SerializeField] private Text label;
        [SerializeField] private SegmentedRingGraphic levelRing;
        [SerializeField] private Button upgradeButton;
        [Tooltip("Shown while the player is dead.")]
        [SerializeField] private GameObject blockedIcon;
        [SerializeField] private SkillAimJoystickView aimJoystick;
        [SerializeField] private SkillButtonFeedback feedback;
        [Tooltip("Drag length (canvas units) that reaches the full aim distance of ground-target skills.")]
        [SerializeField, Min(1f)] private float aimDragRadius = 150f;

        private static readonly Color LockedTint = new Color(0.35f, 0.35f, 0.35f, 1f);
        private static readonly Color NoManaTint = new Color(0.45f, 0.55f, 1f, 1f);
        // Screen pixels the pointer must leave the button center before the drag counts as aiming.
        private const float AimDeadZonePixels = 20f;

        private int _renderedLevel = -1;
        private bool _wasCoolingDown;
        private bool _held;
        private Canvas _canvas;

        public int CombatSlot => combatSlot;

        private bool IsSkillSlot => combatSlot != PlayerCombat.BasicAttackSlot;

        public void Configure(int slot)
        {
            combatSlot = Mathf.Clamp(slot, 0, PlayerCombat.SlotCount - 1);
            _renderedLevel = -1;
        }

        private void Awake()
        {
            if (button == null)
                button = GetComponent<Button>();
            _canvas = GetComponentInParent<Canvas>();
            upgradeButton?.onClick.AddListener(HandleUpgradeClicked);
            if (upgradeButton != null)
                upgradeButton.gameObject.SetActive(false);
            if (cooldownOverlay != null)
                cooldownOverlay.fillAmount = 0f;
        }

        private void OnDestroy()
        {
            upgradeButton?.onClick.RemoveListener(HandleUpgradeClicked);
        }

        private void LateUpdate()
        {
            PlayerProgression local = PlayerProgression.FindLocal();
            PlayerCombat combat = PlayerCombat.FindLocal();
            if (local == null || combat == null)
            {
                SetCooldown(0f, 0f);
                return;
            }

            SkillDefinition skill = combat.GetSkill(combatSlot);
            int level = combat.GetSkillLevel(combatSlot);
            bool unlocked = skill != null && level > 0;

            UpdateIcon(local, skill, unlocked);
            if (button != null)
                button.interactable = unlocked;

            CharacterVitals vitals = local.Controller != null ? local.Controller.Vitals : null;
            SetActive(blockedIcon, unlocked && vitals != null && vitals.IsDead);
            UpdateCooldown(combat, unlocked);
            UpdateLevel(skill, level, unlocked);
            UpdateUpgradeButton(local);
        }

        private void UpdateIcon(PlayerProgression local, SkillDefinition skill, bool unlocked)
        {
            if (icon == null)
                return;

            if (skill != null && skill.Icon != null)
                icon.sprite = skill.Icon;
            bool hasMana = local.Controller == null || local.Controller.Vitals == null || skill == null
                || local.Controller.Vitals.CurrentMana >= CharacterSkillCaster.GetManaCost(skill);
            icon.color = !unlocked ? LockedTint : hasMana ? Color.white : NoManaTint;
        }

        private void UpdateCooldown(PlayerCombat combat, bool unlocked)
        {
            float remaining = unlocked ? combat.GetCooldownRemaining(combatSlot) : 0f;
            float duration = unlocked ? combat.GetCooldownDuration(combatSlot) : 0f;
            SetCooldown(remaining, duration);

            bool coolingDown = remaining > 0f;
            if (_wasCoolingDown && !coolingDown && feedback != null)
                feedback.PlayReady();
            _wasCoolingDown = coolingDown;
        }

        private void UpdateLevel(SkillDefinition skill, int level, bool unlocked)
        {
            if (level == _renderedLevel)
                return;

            // The ring always shows every level slot; reached levels use the active (gold) color.
            if (levelRing != null)
            {
                levelRing.SetFilledSegments(Mathf.Max(0, level));
                SetActive(levelRing.gameObject, IsSkillSlot);
            }

            if (label != null)
            {
                label.text = skill != null ? skill.DisplayName : "-";
                SetActive(label.gameObject, IsSkillSlot && !unlocked);
            }

            // The first bind is not a level-up.
            if (_renderedLevel >= 0 && level > _renderedLevel && feedback != null)
                feedback.PlayLevelUp();
            _renderedLevel = level;
        }

        /// <summary>Shows "+" while a skill point can be spent on this skill.</summary>
        private void UpdateUpgradeButton(PlayerProgression local)
        {
            if (upgradeButton != null)
                SetActive(upgradeButton.gameObject, IsSkillSlot && local.CanLevelUpSkill(combatSlot - 1));
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (button != null && !button.IsInteractable())
                return;

            // A press held through another skill's cast is still sent; the server casts it once that cast ends.
            SetHeld(true);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            CancelAimZone cancelZone = CancelAimZone.Active;
            if (_held && cancelZone != null && cancelZone.Contains(eventData.position, eventData.pressEventCamera))
                FusionInputCollector.SetUiCancel();

            if (cancelZone != null)
                cancelZone.SetHighlighted(false);
            SetHeld(false);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_held)
                return;

            Vector2 center = RectTransformUtility.WorldToScreenPoint(eventData.pressEventCamera, transform.position);
            Vector2 offset = eventData.position - center;
            float scale = _canvas != null ? _canvas.rootCanvas.scaleFactor : 1f;
            bool aiming = offset.sqrMagnitude > AimDeadZonePixels * AimDeadZonePixels;
            FusionInputCollector.SetUiAim(aiming ? offset / (aimDragRadius * scale) : Vector2.zero);

            if (aimJoystick != null)
            {
                if (aiming)
                    aimJoystick.Show(offset / scale, aimDragRadius);
                else
                    aimJoystick.Hide();
            }

            CancelAimZone cancelZone = CancelAimZone.Active;
            if (cancelZone != null)
                cancelZone.SetHighlighted(cancelZone.Contains(eventData.position, eventData.pressEventCamera));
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
            {
                FusionInputCollector.SetUiAim(Vector2.zero);
                if (aimJoystick != null)
                    aimJoystick.Hide();
            }
        }

        private void HandleUpgradeClicked()
        {
            if (IsSkillSlot)
                PlayerProgression.FindLocal()?.RequestSkillLevelUp(combatSlot - 1);

            // Deselect so Space (the dev level-up key, also UI "Submit") does not click "+" again.
            if (EventSystem.current != null && upgradeButton != null
                && EventSystem.current.currentSelectedGameObject == upgradeButton.gameObject)
                EventSystem.current.SetSelectedGameObject(null);
        }

        private void SetCooldown(float remaining, float duration)
        {
            string text = SkillCooldownFormat.Format(remaining);
            if (cooldownText != null && cooldownText.text != text)
                cooldownText.text = text;
            if (cooldownOverlay != null)
                cooldownOverlay.fillAmount = duration > 0f ? Mathf.Clamp01(remaining / duration) : 0f;
        }

        private static void SetActive(GameObject target, bool active)
        {
            if (target != null && target.activeSelf != active)
                target.SetActive(active);
        }
    }
}
