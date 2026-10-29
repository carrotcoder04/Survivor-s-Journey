using Fusion;
using Gameplay;
using Gameplay.Combat;
using UnityEngine;

namespace Network.Photon
{
    /// <summary>
    /// Client-side auto battle (HUD "AUTO" toggle). While on, it only adds input the player could press by hand:
    /// it selects the closest living enemy in range (keeping a hand-picked one), holds the basic attack, and presses
    /// the highest castable skill aimed at the target. The server validates everything as usual. Movement stays manual.
    /// </summary>
    public static class AutoBattle
    {
        private const string PrefsKey = "AutoBattle.Enabled";
        public const float AcquireRange = 3f;
        private const float PressSeconds = 0.12f;
        private const float ChannelSeconds = 1.2f;
        private const float SettleSeconds = 0.35f;

        private enum Phase
        {
            Idle,
            Holding,
            Release,
            Settle
        }

        private static readonly bool[] Castable = new bool[PlayerCombat.SlotCount];
        private static bool? _enabled;
        private static Phase _phase;
        private static int _slot = -1;
        private static float _phaseUntil;

        public static bool Enabled
        {
            get
            {
                _enabled ??= PlayerPrefs.GetInt(PrefsKey, 0) == 1;
                return _enabled.Value;
            }
            set
            {
                _enabled = value;
                PlayerPrefs.SetInt(PrefsKey, value ? 1 : 0);
                if (!value)
                    Reset();
            }
        }

        /// <summary>
        /// Called once per input sample after the player's own input. Adds the auto presses; an explicit hand aim
        /// (<paramref name="manualAim"/>) always wins over the auto aim.
        /// </summary>
        public static void Sample(ref NetworkButtons buttons, ref Vector2 aim, bool manualAim)
        {
            if (!Enabled)
                return;

            PlayerCombat combat = PlayerCombat.FindLocal();
            Transform player = LocalPlayerCamera.Target;
            if (combat == null || player == null || !MatchDirector.IsGameplayRunning || IsLocalDead(combat))
            {
                Reset();
                return;
            }

            EnemyController target = ResolveTarget(player.position);
            if (target == null)
            {
                Reset();
                return;
            }

            buttons.Set((int)PlayerInputButton.BasicAttack, true);
            Vector2 toTarget = (Vector2)(target.transform.position - player.position);
            switch (_phase)
            {
                case Phase.Idle:
                    _slot = ChooseSkill(combat);
                    if (_slot < 0)
                        return;

                    SkillDefinition chosen = combat.GetSkill(_slot);
                    _phase = Phase.Holding;
                    _phaseUntil = Time.unscaledTime + (chosen != null && chosen.Channeled ? ChannelSeconds : PressSeconds);
                    goto case Phase.Holding;

                case Phase.Holding:
                    buttons.Set(_slot, true);
                    if (!manualAim)
                        aim = AimFor(combat, toTarget);
                    if (Time.unscaledTime >= _phaseUntil)
                        _phase = Phase.Release;
                    return;

                case Phase.Release:
                    // One sample with the button up (and the aim still set) casts release-to-cast skills.
                    if (!manualAim)
                        aim = AimFor(combat, toTarget);
                    _phase = Phase.Settle;
                    _phaseUntil = Time.unscaledTime + SettleSeconds;
                    return;

                case Phase.Settle:
                    if (Time.unscaledTime >= _phaseUntil)
                        _phase = Phase.Idle;
                    return;
            }
        }

        private static Vector2 AimFor(PlayerCombat combat, Vector2 toTarget)
        {
            SkillDefinition skill = combat.GetSkill(_slot);
            return AutoBattleRules.AimToward(toTarget, skill != null && skill.IsGroundTargeted ? skill.TargetRange : 0f);
        }

        private static int ChooseSkill(PlayerCombat combat)
        {
            CharacterVitals vitals = combat.GetComponentInParent<PlayerController>()?.Vitals;
            bool busy = combat.IsCastAnimationActive || combat.IsAiming;
            for (int slot = 0; slot < Castable.Length; slot++)
            {
                SkillDefinition skill = combat.GetSkill(slot);
                Castable[slot] = slot > PlayerCombat.BasicAttackSlot
                    && !busy
                    && skill != null
                    && combat.IsSlotUnlocked(slot)
                    && combat.GetCooldownRemaining(slot) <= 0f
                    && (vitals == null || vitals.CurrentMana >= CharacterSkillCaster.GetManaCost(skill));
            }

            return AutoBattleRules.ChooseSkillSlot(Castable);
        }

        /// <summary>The selected enemy while it is alive and in range, otherwise the closest one in range (selected).</summary>
        private static EnemyController ResolveTarget(Vector2 position)
        {
            EnemyController selected = TargetSelection.Selected;
            if (IsValidTarget(selected, position))
                return selected;

            EnemyController closest = null;
            float closestDistance = AcquireRange * AcquireRange;
            foreach (EnemyController enemy in EnemyController.All)
            {
                if (!IsValidTarget(enemy, position))
                    continue;

                float distance = ((Vector2)enemy.transform.position - position).sqrMagnitude;
                if (distance > closestDistance)
                    continue;

                closestDistance = distance;
                closest = enemy;
            }

            if (closest != null)
                TargetSelection.SetSelected(closest);
            return closest;
        }

        private static bool IsValidTarget(EnemyController enemy, Vector2 position)
        {
            return enemy != null
                && enemy.Object != null
                && enemy.Object.IsValid
                && enemy.IsAlive
                && ((Vector2)enemy.transform.position - position).sqrMagnitude <= AcquireRange * AcquireRange;
        }

        private static bool IsLocalDead(PlayerCombat combat)
        {
            CharacterVitals vitals = combat.GetComponentInParent<PlayerController>()?.Vitals;
            return vitals != null && vitals.IsDead;
        }

        private static void Reset()
        {
            _phase = Phase.Idle;
            _slot = -1;
        }
    }
}
