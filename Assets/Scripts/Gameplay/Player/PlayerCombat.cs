using Fusion;
using Gameplay;
using Gameplay.Data;
using Gameplay.Stats;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>A shot a turret skill fired on the server; clients draw it from this.</summary>
    public struct TurretShotEvent : INetworkStruct
    {
        public Vector2 Origin;
        public Vector2 Direction;
        public int Slot;
    }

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
        private const string ClassStatSource = "hero-class";
        private const int TurretShotCapacity = 8;

        [SerializeField] private HeroDefinition hero;
        [SerializeField] private CharacterSkillCaster skillCaster;
        [SerializeField] private CharacterStats characterStats;
        [SerializeField] private CharacterVitals characterVitals;
        [SerializeField] private PlayerProgression progression;

        [Networked, Capacity(SlotCount)]
        private NetworkArray<TickTimer> _cooldowns => default;

        [Networked, Capacity(SlotCount)]
        private NetworkArray<float> _cooldownDurations => default;

        /// <summary>Ring of the latest turret shots; <see cref="_turretShotCount"/> says how many were ever fired.</summary>
        [Networked, Capacity(TurretShotCapacity)]
        private NetworkArray<TurretShotEvent> _turretShots => default;

        [Networked]
        private int _turretShotCount { get; set; }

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

        /// <summary>Aim the server actually used for the last cast (auto-aim included); visuals follow it.</summary>
        [Networked]
        private Vector2 _lastCastAim { get; set; }

        private float _predictionUntil;
        private int _predictedSlot = -1;
        private int _predictedAimSlot = -1;
        // Slot whose aim was cancelled while its button is still held; it cannot start again until released.
        private int _cancelledSlot = -1;
        private Vector2 _localAim;
        private CharacterStatus _status;
        private bool _hasExplicitAim;
        private SkillVisualController _visuals;
        private int _renderedTurretShots;
        private bool _isServerProcess;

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
        public Vector2 LastCastAim => _lastCastAim;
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
            _isServerProcess = DedicatedServerLaunchOptions.IsDedicatedServerProcess;
            // A late joiner does not replay shots fired before it arrived.
            _renderedTurretShots = _turretShotCount;
            bool classStatsApplied = ApplyClassStats();
            if (HasStateAuthority)
            {
                if (skillCaster != null)
                    skillCaster.TurretShotFired += OnTurretShotFired;
                _activeSlot = -1;
                _lastCastSlot = -1;
                _aimingSlot = -1;
                _aimDirection = Vector2.right;
                // Start the match at full health / mana with the class multipliers in place.
                if (classStatsApplied)
                    characterVitals?.ResetResources();
            }
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (skillCaster != null)
                skillCaster.TurretShotFired -= OnTurretShotFired;
        }

        /// <summary>Server: records a turret shot so every peer can draw it.</summary>
        private void OnTurretShotFired(SkillDefinition skill, Vector2 origin, Vector2 direction)
        {
            int slot = -1;
            for (int candidate = 1; candidate < SlotCount; candidate++)
            {
                if (GetSkill(candidate) == skill)
                {
                    slot = candidate;
                    break;
                }
            }

            if (slot < 0)
                return;

            _turretShots.Set(_turretShotCount % TurretShotCapacity, new TurretShotEvent { Origin = origin, Direction = direction, Slot = slot });
            _turretShotCount++;
        }

        /// <summary>Every peer except a dedicated server: draws the turret shots the server fired since the last frame.</summary>
        public override void Render()
        {
            int count = _turretShotCount;
            if (_isServerProcess || count == _renderedTurretShots)
                return;

            if (_visuals == null)
                CacheReferences();
            if (_visuals != null)
            {
                // Shots older than the ring are gone; skip them instead of reading overwritten slots.
                for (int shot = Mathf.Max(_renderedTurretShots, count - TurretShotCapacity); shot < count; shot++)
                {
                    TurretShotEvent fired = _turretShots[shot % TurretShotCapacity];
                    _visuals.PlayTurretShot(GetSkill(fired.Slot), fired.Origin, fired.Direction);
                }
            }

            _renderedTurretShots = count;
        }

        /// <summary>
        /// Every peer: the hero's class multipliers as modifiers on top of the base (profile or backend) stats.
        /// </summary>
        /// <returns>True when at least one multiplier was applied.</returns>
        private bool ApplyClassStats()
        {
            if (characterStats == null || hero == null)
                return false;

            characterStats.RemoveModifiersFromSource(ClassStatSource);
            bool applied = false;
            foreach (ClassStatModifier modifier in hero.ClassStatModifiers)
            {
                if (Mathf.Approximately(modifier.multiplier, 1f) || modifier.multiplier <= 0f)
                    continue;

                characterStats.AddModifier(modifier.stat, modifier.multiplier, StatModifierOperation.Multiplicative, ClassStatSource);
                applied = true;
            }

            return applied;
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
            _status ??= CharacterStatus.Find(this);
            // A stunned player is treated like a dead one here: casts and channels end, aiming is dropped.
            bool isDead = (characterVitals != null && characterVitals.IsDead) || (_status != null && _status.IsStunned);
            bool cancelAim = hasInput && input.Buttons.IsSet((int)PlayerInputButton.CancelAim);
            _hasExplicitAim = hasInput && input.Aim.sqrMagnitude > 0.0001f;
            if (hasInput)
                TrackAim(input);
            // Cleared on input-less ticks so a deselected or despawned enemy is never kept.
            if (skillCaster != null)
                skillCaster.PreferredTarget = hasInput ? ResolveSelectedTarget(input.Target) : null;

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
        /// A held skill button also blocks it: the client learns about the cast / aim one round trip late, so
        /// _castActive / IsAiming alone would let its aim follow the move while the server's stays put.
        /// </summary>
        private void TrackAim(NetworkPlayerInput input)
        {
            Vector2 aim;
            if (input.Aim.sqrMagnitude > 0.0001f)
                aim = Vector2.ClampMagnitude(input.Aim, 1f);
            else if (!_castActive && !IsAiming && !IsAnySkillHeld(input) && Mathf.Abs(input.Move.x) > 0.01f)
                aim = new Vector2(Mathf.Sign(input.Move.x), 0f);
            else
                return;

            if (HasStateAuthority)
                _aimDirection = aim;
            else if (Object.HasInputAuthority && Runner.IsForward)
                _localAim = aim;
        }

        private static bool IsAnySkillHeld(NetworkPlayerInput input)
        {
            for (int slot = BasicAttackSlot + 1; slot < SlotCount; slot++)
            {
                if (input.Buttons.IsSet(slot))
                    return true;
            }

            return false;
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
            if (!TryResolveCastAim(skill, out Vector2 aim))
                return;

            bool cast = skill.UsesHitShape
                ? skillCaster.TryCastShapeAuthoritative(skill, level, aim)
                : skill.IsProjectile
                    ? skillCaster.TryLaunchProjectileAuthoritative(skill, level, aim)
                    : skill.IsChain
                        ? skillCaster.TryLaunchChainAuthoritative(skill, level, aim)
                        : skillCaster.TryCastAuthoritative(skill, level, Random.value, aim, out _);
            if (!cast)
                return;

            _lastCastAim = aim;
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
        /// Aim for a cast. Auto-aim skills without an explicit aim this tick turn toward the selected / closest
        /// enemy in range; with Requires Target and nobody in range the cast is refused (no mana, no cooldown).
        /// Every other skill uses the tracked aim, exactly as before.
        /// </summary>
        private bool TryResolveCastAim(SkillDefinition skill, out Vector2 aim)
        {
            aim = _aimDirection;
            if (skill.AutoAimRange <= 0f || _hasExplicitAim)
                return true;

            if (skillCaster.TryFindAutoAim(skill, skill.AutoAimRange, out Vector2 direction))
            {
                aim = direction;
                return true;
            }

            return !skill.RequiresTarget;
        }

        /// <summary>
        /// The direction the server's auto-aim will pick for <paramref name="skill"/> (see <see cref="TryResolveCastAim"/>),
        /// so a predicted cast faces the same enemy. False when the skill has no auto-aim, the player aims by hand
        /// or nobody is in range.
        /// </summary>
        public bool TryPredictAutoAim(SkillDefinition skill, out Vector2 direction)
        {
            direction = Vector2.zero;
            return skill != null && skill.AutoAimRange > 0f && !_hasExplicitAim && skillCaster != null
                && skillCaster.TryFindAutoAim(skill, skill.AutoAimRange, out direction);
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
            if (_visuals == null && controller != null)
                _visuals = controller.SkillVisuals;
            if (progression == null)
                progression = controller != null
                    ? controller.GetComponentInChildren<PlayerProgression>(true)
                    : GetComponentInChildren<PlayerProgression>(true);
        }
    }
}
