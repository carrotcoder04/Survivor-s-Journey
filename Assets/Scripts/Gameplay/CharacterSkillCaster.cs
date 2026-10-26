using System.Collections.Generic;
using Gameplay.Combat;
using Gameplay.Stats;
using Fusion;
using Network.Photon;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// Executes the authoritative skill pipeline after its caller validates timing.
    /// It owns skill resource/config validation, target resolution, damage, and hit application.
    /// Every skill (basic attack included) is described by a SkillDefinition, so new skills are data.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterSkillCaster : MonoBehaviour
    {
        [SerializeField] private SkillDefinition skillDefinition;
        [SerializeField] private CharacterStats stats;
        [SerializeField] private CharacterVitals vitals;
        [SerializeField] private SkillVisualController visualController;
        [SerializeField] private Transform hitOrigin;
        [SerializeField, Min(1)] private int targetBufferCapacity = 16;

        private readonly List<CharacterVitals> _targets = new List<CharacterVitals>();
        private Collider2D[] _targetBuffer;
        private PlayerController _playerController;
        private NetworkObject _networkObject;

        public SkillDefinition SkillDefinition => skillDefinition;
        public CharacterStats Stats => stats;
        public CharacterVitals Vitals => vitals;
        public float SkillDamage => stats != null && skillDefinition != null
            ? CharacterStatRules.GetSkillDamage(stats, skillDefinition.BaseDamage)
            : 0f;

        private void Awake()
        {
            CacheReferences();
            EnsureTargetBuffer();
        }

        /// <summary>Mana actually charged for <paramref name="skill"/> (zero while MatchConfig.FreeSkillMana is on).</summary>
        public static float GetManaCost(SkillDefinition skill)
        {
            if (skill == null || (MatchDirector.Config != null && MatchDirector.Config.FreeSkillMana))
                return 0f;

            return skill.ManaCost;
        }

        public bool TryCastAuthoritative(float criticalRoll, out SkillCastResult result)
        {
            return TryCastAuthoritative(skillDefinition, 1, criticalRoll, out result);
        }

        /// <summary>
        /// Validates mana and targets, then applies damage. Only the state authority may call this.
        /// Damage is always computed here from server stats; clients never send damage values.
        /// </summary>
        public bool TryCastAuthoritative(
            SkillDefinition skill,
            int skillLevel,
            float criticalRoll,
            out SkillCastResult result)
        {
            return TryCastAuthoritative(skill, skillLevel, criticalRoll, Vector2.zero, out result);
        }

        /// <param name="aim">Aim direction for aimable skills; zero uses the skill's default hit center.</param>
        public bool TryCastAuthoritative(
            SkillDefinition skill,
            int skillLevel,
            float criticalRoll,
            Vector2 aim,
            out SkillCastResult result)
        {
            CacheReferences();
            EnsureTargetBuffer();
            result = default;

            if (_networkObject != null && !_networkObject.HasStateAuthority)
                return false;

            if (skill == null || stats == null || vitals == null || vitals.IsDead)
                return false;

            ResolveTargets(skill, aim);
            if (skill.RequiresTarget && _targets.Count == 0)
                return false;

            if (!vitals.TrySpendMana(GetManaCost(skill)))
                return false;

            CharacterVitals firstTarget = null;
            DamageResult firstDamage = new DamageResult(0f, false);
            float levelMultiplier = skill.GetDamageMultiplierForLevel(skillLevel);
            for (int index = 0; index < _targets.Count; index++)
            {
                CharacterVitals target = _targets[index];
                DamageResult damage = CalculateDamage(skill, target, criticalRoll, levelMultiplier);
                target.ApplyDamage(damage.Amount);
                if (firstTarget == null)
                {
                    firstTarget = target;
                    firstDamage = damage;
                }
            }

            result = new SkillCastResult(true, firstTarget, firstDamage);
            return true;
        }

        /// <summary>
        /// Cheap pre-check used by prediction and the basic attack: is there a hostile in range now?
        /// </summary>
        public bool HasTargetInRange(SkillDefinition skill)
        {
            CacheReferences();
            EnsureTargetBuffer();
            return skill != null && SkillTargetResolver.ResolveClosest(
                GetHitCenter(skill, Vector2.zero),
                skill.HitRadius,
                skill.TargetLayers.value,
                transform.root,
                vitals,
                _targetBuffer) != null;
        }

        public void SetSkillDefinition(SkillDefinition definition)
        {
            skillDefinition = definition;
        }

        private DamageResult CalculateDamage(
            SkillDefinition skill,
            CharacterVitals target,
            float criticalRoll,
            float levelMultiplier)
        {
            DamageResult damage = skill.DamageSource == SkillDamageSource.AttackPower
                ? CombatDamageCalculator.CalculateBasicAttack(stats, target.Stats, criticalRoll)
                : CombatDamageCalculator.CalculateSkill(stats, target.Stats, skill.BaseDamage, criticalRoll);

            float multiplier = levelMultiplier;
            if (skill.DamageSource == SkillDamageSource.AttackPower)
                multiplier *= skill.AttackPowerMultiplier;

            return new DamageResult(damage.Amount * multiplier, damage.IsCritical);
        }

        private void ResolveTargets(SkillDefinition skill, Vector2 aim)
        {
            _targets.Clear();
            Vector2 center = GetHitCenter(skill, aim);
            if (skill.Targeting == SkillTargeting.AllInRadius)
            {
                SkillTargetResolver.ResolveAll(
                    center,
                    skill.HitRadius,
                    skill.TargetLayers.value,
                    transform.root,
                    vitals,
                    _targetBuffer,
                    _targets,
                    skill.MaxTargets);
                return;
            }

            CharacterVitals closest = SkillTargetResolver.ResolveClosest(
                center,
                skill.HitRadius,
                skill.TargetLayers.value,
                transform.root,
                vitals,
                _targetBuffer);
            if (closest != null)
                _targets.Add(closest);
        }

        private Vector2 GetHitCenter(SkillDefinition skill, Vector2 aim)
        {
            Transform skillPosition = _playerController != null ? _playerController.SkillPosition : null;
            if (skill.Aimable && aim.sqrMagnitude > 0.0001f)
            {
                // SkillPos orbits its parent with the aim, so the parent is the stable pivot.
                Transform pivot = skillPosition != null && skillPosition.parent != null
                    ? skillPosition.parent
                    : transform;
                return (Vector2)pivot.position + aim.normalized * skill.AimHitDistance + skill.HitOffset;
            }

            Transform origin = hitOrigin != null
                ? hitOrigin
                : skillPosition != null
                    ? skillPosition
                    : transform;

            return origin.position + (Vector3)skill.HitOffset;
        }

        private void CacheReferences()
        {
            if (_networkObject == null)
                _networkObject = GetComponentInParent<NetworkObject>();

            if (_playerController == null)
                _playerController = GetComponentInParent<PlayerController>();

            if (stats == null)
                stats = _playerController != null
                    ? _playerController.Stats
                    : GetComponentInChildren<CharacterStats>(true);
            if (vitals == null)
                vitals = _playerController != null
                    ? _playerController.Vitals
                    : GetComponentInChildren<CharacterVitals>(true);
            if (visualController == null && _playerController != null)
                visualController = _playerController.SkillVisuals;
            if (skillDefinition == null && visualController != null)
                skillDefinition = visualController.ConfiguredSkill;
        }

        private void EnsureTargetBuffer()
        {
            if (_targetBuffer == null)
                _targetBuffer = new Collider2D[Mathf.Max(1, targetBufferCapacity)];
        }
    }
}
