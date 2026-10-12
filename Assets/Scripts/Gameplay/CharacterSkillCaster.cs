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

        private Collider2D[] _targetBuffer;
        private PlayerController _playerController;
        private NetworkObject _networkObject;

        public SkillDefinition SkillDefinition => skillDefinition;
        public float SkillDamage => stats != null && skillDefinition != null
            ? CharacterStatRules.GetSkillDamage(stats, skillDefinition.BaseDamage)
            : 0f;

        private void Awake()
        {
            CacheReferences();
            EnsureTargetBuffer();
        }

        public bool TryCastAuthoritative(float criticalRoll, out SkillCastResult result)
        {
            CacheReferences();
            result = default;

            if (_networkObject != null && !_networkObject.HasStateAuthority)
                return false;

            if (skillDefinition == null || stats == null || vitals == null)
                return false;

            if (vitals.IsDead || !vitals.TrySpendMana(skillDefinition.ManaCost))
                return false;

            CharacterVitals target = ResolveTarget();
            DamageResult damage = target == null
                ? new DamageResult(0f, false)
                : CombatDamageCalculator.CalculateSkill(
                    stats,
                    target.Stats,
                    skillDefinition.BaseDamage,
                    criticalRoll);

            if (target != null)
                target.ApplyDamage(damage.Amount);

            result = new SkillCastResult(true, target, damage);
            return true;
        }

        public void SetSkillDefinition(SkillDefinition definition)
        {
            skillDefinition = definition;
        }

        private CharacterVitals ResolveTarget()
        {
            Transform origin = hitOrigin != null
                ? hitOrigin
                : _playerController != null && _playerController.SkillPosition != null
                    ? _playerController.SkillPosition
                    : transform;

            return SkillTargetResolver.ResolveClosest(
                origin.position + (Vector3)skillDefinition.HitOffset,
                skillDefinition.HitRadius,
                skillDefinition.TargetLayers.value,
                transform.root,
                vitals,
                _targetBuffer);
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
