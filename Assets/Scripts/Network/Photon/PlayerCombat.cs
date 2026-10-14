using Fusion;
using Gameplay;
using Gameplay.Data;
using Gameplay.Stats;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Authoritative basic attack + four-skill casting for one player.
    /// Combat slot 0 = basic attack, 1..4 = hero skills 1..4 (skill index = slot - 1).
    /// The server validates unlock state, cooldown (tick timers), mana, targets and damage;
    /// the input-authority client only predicts the presentation of skills it believes are castable.
    /// PlayerMovement drives <see cref="SimulateTick"/> so combat and movement run in a fixed order.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerCombat : NetworkBehaviour
    {
        public const int SlotCount = 5;
        public const int BasicAttackSlot = 0;
        private const float PredictionWindowSeconds = 0.5f;

        [SerializeField] private HeroDefinition hero;
        [SerializeField] private CharacterSkillCaster skillCaster;
        [SerializeField] private CharacterStats characterStats;
        [SerializeField] private CharacterVitals characterVitals;
        [SerializeField] private PlayerProgression progression;

        [Networked, Capacity(SlotCount)]
        private NetworkArray<TickTimer> _cooldowns => default;

        [Networked, Capacity(SlotCount)]
        private NetworkArray<float> _cooldownDurations => default;

        [Networked]
        private TickTimer _castTimer { get; set; }

        [Networked]
        private NetworkBool _castActive { get; set; }

        [Networked]
        private int _activeSlot { get; set; }

        [Networked]
        private int _lastCastSlot { get; set; }

        [Networked]
        private int _castSequence { get; set; }

        private float _predictionUntil;
        private int _predictedSlot = -1;

        public HeroDefinition Hero => hero;
        public bool IsCastAnimationActive => _castActive;
        public int CastSequence => _castSequence;
        public SkillDefinition ActiveSkill => _castActive ? GetSkill(_activeSlot) : null;
        public SkillDefinition LastCastSkill => GetSkill(_lastCastSlot);
        public bool IsPredictingCast => Object != null
            && Object.HasInputAuthority
            && !_castActive
            && Time.time < _predictionUntil;
        public SkillDefinition PredictedSkill => GetSkill(_predictedSlot);

        private void Awake()
        {
            CacheReferences();
        }

        public override void Spawned()
        {
            CacheReferences();
            if (HasStateAuthority)
            {
                _activeSlot = -1;
                _lastCastSlot = -1;
            }
        }

        public SkillDefinition GetSkill(int slot)
        {
            return hero != null && slot >= 0 && slot < SlotCount ? hero.GetSkillForSlot(slot) : null;
        }

        public int GetSkillLevel(int slot)
        {
            if (slot == BasicAttackSlot)
                return GetSkill(slot) != null ? 1 : 0;

            return progression != null ? progression.GetSkillLevel(slot - 1) : (slot == 1 ? 1 : 0);
        }

        public bool IsSlotUnlocked(int slot)
        {
            return GetSkill(slot) != null && GetSkillLevel(slot) > 0;
        }

        public float GetCooldownRemaining(int slot)
        {
            if (Runner == null || slot < 0 || slot >= SlotCount)
                return 0f;

            TickTimer timer = _cooldowns[slot];
            if (timer.ExpiredOrNotRunning(Runner))
                return 0f;

            return timer.RemainingTime(Runner) ?? 0f;
        }

        public float GetCooldownDuration(int slot)
        {
            return slot >= 0 && slot < SlotCount ? _cooldownDurations[slot] : 0f;
        }

        public void ClearPrediction()
        {
            _predictionUntil = 0f;
            _predictedSlot = -1;
        }

        /// <summary>
        /// One combat tick. Runs on the server (authoritative) and on the input-authority client
        /// (prediction only; it never applies damage or spends mana).
        /// </summary>
        public void SimulateTick(NetworkPlayerInput input, bool gameplayAllowed)
        {
            if (HasStateAuthority && _castActive && _castTimer.ExpiredOrNotRunning(Runner))
                EndCast();

            bool isDead = characterVitals != null && characterVitals.IsDead;
            if (!gameplayAllowed || isDead)
            {
                if (HasStateAuthority && _castActive)
                    EndCast();
                return;
            }

            if (_castActive)
                return;

            int slot = SelectRequestedSlot(input);
            if (slot < 0)
                return;

            if (HasStateAuthority)
                TryCastAuthoritative(slot);
            else if (Object.HasInputAuthority && Runner.IsForward)
                PredictCast(slot);
        }

        /// <summary>Skills take priority over the basic attack when several buttons are held.</summary>
        private int SelectRequestedSlot(NetworkPlayerInput input)
        {
            for (int slot = SlotCount - 1; slot >= BasicAttackSlot; slot--)
            {
                if (input.Buttons.IsSet(slot) && CanAttemptCast(slot))
                    return slot;
            }

            return -1;
        }

        private bool CanAttemptCast(int slot)
        {
            SkillDefinition skill = GetSkill(slot);
            return skill != null
                && IsSlotUnlocked(slot)
                && _cooldowns[slot].ExpiredOrNotRunning(Runner)
                && (characterVitals == null || characterVitals.CurrentMana >= skill.ManaCost);
        }

        private void TryCastAuthoritative(int slot)
        {
            SkillDefinition skill = GetSkill(slot);
            if (skill == null || skillCaster == null)
                return;

            int level = Mathf.Max(1, GetSkillLevel(slot));
            if (!skillCaster.TryCastAuthoritative(skill, level, Random.value, out _))
                return;

            float cooldown = ResolveCooldown(skill, level);
            _cooldowns.Set(slot, cooldown > 0f ? TickTimer.CreateFromSeconds(Runner, cooldown) : TickTimer.None);
            _cooldownDurations.Set(slot, cooldown);
            _lastCastSlot = slot;
            _castSequence++;

            if (skill.PlaysCastAnimation)
            {
                _castActive = true;
                _activeSlot = slot;
                _castTimer = TickTimer.CreateFromSeconds(Runner, skill.CastDuration);
            }
        }

        private float ResolveCooldown(SkillDefinition skill, int level)
        {
            float baseCooldown = skill.UseAttackSpeedAsCooldown
                ? CharacterStatRules.GetAttackInterval(characterStats)
                : CharacterStatRules.GetCooldownDuration(characterStats, skill.Cooldown);
            return baseCooldown * skill.GetCooldownMultiplierForLevel(level);
        }

        /// <summary>
        /// Predicts only what the server will also accept (unlock, cooldown, mana, alive), so a
        /// rejected cast never starts and then gets cut off.
        /// </summary>
        private void PredictCast(int slot)
        {
            SkillDefinition skill = GetSkill(slot);
            if (skill == null || !skill.PlaysCastAnimation || Time.time < _predictionUntil)
                return;

            _predictedSlot = slot;
            _predictionUntil = Time.time + Mathf.Min(skill.CastDuration, PredictionWindowSeconds);
        }

        private void EndCast()
        {
            _castActive = false;
            _activeSlot = -1;
            _castTimer = TickTimer.None;
        }

        private void CacheReferences()
        {
            PlayerController controller = GetComponentInParent<PlayerController>();
            if (skillCaster == null)
                skillCaster = controller != null ? controller.SkillCaster : GetComponentInChildren<CharacterSkillCaster>(true);
            if (characterStats == null)
                characterStats = controller != null ? controller.Stats : GetComponentInChildren<CharacterStats>(true);
            if (characterVitals == null)
                characterVitals = controller != null ? controller.Vitals : GetComponentInChildren<CharacterVitals>(true);
            if (progression == null)
                progression = controller != null
                    ? controller.GetComponentInChildren<PlayerProgression>(true)
                    : GetComponentInChildren<PlayerProgression>(true);
        }
    }
}
