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
    /// channeled skills keep ticking while their button is held and start their cooldown on release.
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

        [Networked]
        private NetworkBool _channeling { get; set; }

        [Networked]
        private TickTimer _channelTickTimer { get; set; }

        /// <summary>
        /// Last aim (or horizontal facing when not aiming); used by aimable skills.
        /// Length 0..1 = drag distance (ground-target skills); other skills only use the direction.
        /// </summary>
        [Networked]
        private Vector2 _aimDirection { get; set; }

        /// <summary>Release-to-cast slot whose button is held to aim, or -1.</summary>
        [Networked]
        private int _aimingSlot { get; set; }

        private float _predictionUntil;
        private int _predictedSlot = -1;
        private int _predictedAimSlot = -1;
        // Slot whose aim was cancelled while its button is still held; it cannot start again until released.
        private int _cancelledSlot = -1;
        private Vector2 _localAim;

        private static PlayerCombat _local;

        /// <summary>Combat of the player this peer controls (cached), or null.</summary>
        public static PlayerCombat FindLocal()
        {
            if (_local != null && _local.Object != null && _local.Object.IsValid && _local.Object.HasInputAuthority)
                return _local;

            PlayerProgression progression = PlayerProgression.FindLocal();
            _local = progression != null && progression.Controller != null
                ? progression.Controller.GetComponentInChildren<PlayerCombat>(true)
                : null;
            return _local;
        }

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

        /// <summary>Server-confirmed aiming of a release-to-cast skill (slows movement).</summary>
        public bool IsAiming => _aimingSlot >= 0;

        /// <summary>Slot being aimed; the local player sees its own aim before the server confirms. -1 when none.</summary>
        public int AimingSlot => IsAiming ? _aimingSlot : _predictedAimSlot;

        /// <summary>Skill whose aim indicator should show; the local player shows it before the server confirms.</summary>
        public SkillDefinition AimingSkill => GetSkill(AimingSlot);

        /// <summary>The local player uses its own latest input so aiming feels immediate.</summary>
        public Vector2 AimDirection => Object != null && Object.HasInputAuthority && _localAim != Vector2.zero
            ? _localAim
            : _aimDirection;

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
                _aimingSlot = -1;
                _aimDirection = Vector2.right;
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
        public void SimulateTick(NetworkPlayerInput input, bool hasInput, bool gameplayAllowed)
        {
            bool isDead = characterVitals != null && characterVitals.IsDead;
            bool cancelAim = hasInput && input.Buttons.IsSet((int)PlayerInputButton.CancelAim);
            if (hasInput)
            {
                TrackAim(input);
                if (skillCaster != null)
                    skillCaster.PreferredTarget = ResolveSelectedTarget(input.Target);
            }

            if (_cancelledSlot >= 0 && hasInput && !input.Buttons.IsSet(_cancelledSlot))
                _cancelledSlot = -1;

            if (HasStateAuthority)
                skillCaster?.TickProjectilesAuthoritative(Runner.DeltaTime);

            if (_predictedAimSlot >= 0 && cancelAim)
            {
                _cancelledSlot = _predictedAimSlot;
                _predictedAimSlot = -1;
            }
            else if (_predictedAimSlot >= 0 && hasInput && !input.Buttons.IsSet(_predictedAimSlot))
            {
                _predictedAimSlot = -1;
            }

            if (HasStateAuthority && _castActive)
            {
                if (_channeling)
                    UpdateChannel(input, hasInput);
                else if (_castTimer.ExpiredOrNotRunning(Runner))
                    EndCast();
            }

            if (!gameplayAllowed || isDead)
            {
                if (HasStateAuthority && _castActive)
                    EndCast();
                if (HasStateAuthority)
                    _aimingSlot = -1;
                _predictedAimSlot = -1;
                return;
            }

            if (_castActive)
                return;

            if (IsAiming)
            {
                if (HasStateAuthority)
                    UpdateAim(input, hasInput, cancelAim);
                return;
            }

            int slot = SelectRequestedSlot(input);
            if (slot < 0)
                return;

            bool releaseToCast = GetSkill(slot).ReleaseToCast;
            if (HasStateAuthority)
            {
                if (releaseToCast)
                    _aimingSlot = slot;
                else
                    TryCastAuthoritative(slot);
            }
            else if (Object.HasInputAuthority && Runner.IsForward)
            {
                if (releaseToCast)
                    _predictedAimSlot = slot;
                else
                    PredictCast(slot);
            }
        }

        /// <summary>
        /// Server only. Casts the aimed skill when its button is released, toward the last aim; a cancel
        /// drops the aim without casting (no mana, no cooldown).
        /// A tick without input (dropped packet) keeps aiming instead of treating it as a release.
        /// </summary>
        private void UpdateAim(NetworkPlayerInput input, bool hasInput, bool cancelAim)
        {
            if (cancelAim)
            {
                _cancelledSlot = _aimingSlot;
                _aimingSlot = -1;
                return;
            }

            if (!hasInput || input.Buttons.IsSet(_aimingSlot))
                return;

            int slot = _aimingSlot;
            _aimingSlot = -1;
            if (CanAttemptCast(slot))
                TryCastAuthoritative(slot);
        }

        /// <summary>
        /// Explicit aim wins; otherwise the horizontal move direction becomes the default aim
        /// (not while casting, so moving during a channel does not turn the flames).
        /// </summary>
        private void TrackAim(NetworkPlayerInput input)
        {
            Vector2 aim;
            if (input.Aim.sqrMagnitude > 0.0001f)
                aim = Vector2.ClampMagnitude(input.Aim, 1f);
            else if (!_castActive && !IsAiming && Mathf.Abs(input.Move.x) > 0.01f)
                aim = new Vector2(Mathf.Sign(input.Move.x), 0f);
            else
                return;

            if (HasStateAuthority)
                _aimDirection = aim;
            else if (Object.HasInputAuthority && Runner.IsForward)
                _localAim = aim;
        }

        /// <summary>Skills take priority over the basic attack when several buttons are held.</summary>
        private int SelectRequestedSlot(NetworkPlayerInput input)
        {
            for (int slot = SlotCount - 1; slot >= BasicAttackSlot; slot--)
            {
                if (slot != _cancelledSlot && input.Buttons.IsSet(slot) && CanAttemptCast(slot))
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
                && (characterVitals == null || characterVitals.CurrentMana >= CharacterSkillCaster.GetManaCost(skill));
        }

        private void TryCastAuthoritative(int slot)
        {
            SkillDefinition skill = GetSkill(slot);
            if (skill == null || skillCaster == null)
                return;

            int level = Mathf.Max(1, GetSkillLevel(slot));
            bool cast = skill.IsProjectile
                ? skillCaster.TryLaunchProjectileAuthoritative(skill, level, _aimDirection)
                : skill.IsChain
                    ? skillCaster.TryLaunchChainAuthoritative(skill, level, _aimDirection)
                    : skillCaster.TryCastAuthoritative(skill, level, Random.value, _aimDirection, out _);
            if (!cast)
                return;

            _lastCastSlot = slot;
            _castSequence++;

            if (skill.Channeled)
            {
                // The press itself is the first tick; the cooldown waits until the channel ends.
                _channeling = true;
                _castActive = true;
                _activeSlot = slot;
                _castTimer = skill.MaxChannelDuration > 0f
                    ? TickTimer.CreateFromSeconds(Runner, skill.MaxChannelDuration)
                    : TickTimer.None;
                _channelTickTimer = TickTimer.CreateFromSeconds(Runner, skill.ChannelTickInterval);
                return;
            }

            StartCooldown(slot);

            if (skill.PlaysCastAnimation)
            {
                _castActive = true;
                _activeSlot = slot;
                _castTimer = TickTimer.CreateFromSeconds(Runner, skill.CastDuration);
            }
        }

        /// <summary>
        /// Server only. Ends the channel on release, max duration or missing mana; otherwise applies
        /// one damage tick (mana + damage per tick) every ChannelTickInterval.
        /// A tick without input (dropped packet) keeps the channel instead of treating it as a release.
        /// </summary>
        private void UpdateChannel(NetworkPlayerInput input, bool hasInput)
        {
            bool released = hasInput && !input.Buttons.IsSet(_activeSlot);
            bool timedOut = _castTimer.IsRunning && _castTimer.Expired(Runner);
            if (released || timedOut)
            {
                EndCast();
                return;
            }

            if (!_channelTickTimer.ExpiredOrNotRunning(Runner))
                return;

            SkillDefinition skill = GetSkill(_activeSlot);
            int level = Mathf.Max(1, GetSkillLevel(_activeSlot));
            if (skill == null || skillCaster == null
                || !skillCaster.TryCastAuthoritative(skill, level, Random.value, _aimDirection, out _))
            {
                EndCast();
                return;
            }

            _channelTickTimer = TickTimer.CreateFromSeconds(Runner, skill.ChannelTickInterval);
        }

        private void StartCooldown(int slot)
        {
            SkillDefinition skill = GetSkill(slot);
            if (skill == null)
                return;

            float cooldown = ResolveCooldown(skill, Mathf.Max(1, GetSkillLevel(slot)));
            _cooldowns.Set(slot, cooldown > 0f ? TickTimer.CreateFromSeconds(Runner, cooldown) : TickTimer.None);
            _cooldownDurations.Set(slot, cooldown);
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
            if (_channeling)
            {
                _channeling = false;
                _channelTickTimer = TickTimer.None;
                StartCooldown(_activeSlot);
            }

            _castActive = false;
            _activeSlot = -1;
            _castTimer = TickTimer.None;
        }

        /// <summary>The enemy this player selected, or null when unset, despawned or not an enemy.</summary>
        private CharacterVitals ResolveSelectedTarget(NetworkId id)
        {
            if (!id.IsValid || Runner == null || !Runner.TryFindObject(id, out NetworkObject selected) || selected == null)
                return null;

            EnemyController enemy = selected.GetComponent<EnemyController>();
            return enemy != null ? enemy.Vitals : null;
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
