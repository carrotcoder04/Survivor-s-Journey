using Gameplay.Stats;
using Network.Photon;
using UnityEngine;

namespace Gameplay
{
    /// <summary>
    /// Validates a skill cast, spends MP, applies CDR, and starts the animation.
    /// Damage resolution remains in CombatDamageCalculator so targeting stays separate.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterSkillCaster : MonoBehaviour
    {
        [SerializeField] private SkillDefinition skillDefinition;
        [SerializeField] private CharacterStats stats;
        [SerializeField] private CharacterVitals vitals;
        [SerializeField] private PlayerAnimationController animationController;
        [SerializeField] private SkillVisualController visualController;

        private CooldownTimer _cooldownTimer;

        public SkillDefinition SkillDefinition => skillDefinition;
        public float CooldownRemaining => GetCooldownTimer().Remaining;
        public bool IsReady => GetCooldownTimer().IsReady;
        public float SkillDamage => stats != null && skillDefinition != null
            ? CharacterStatRules.GetSkillDamage(stats, skillDefinition.BaseDamage)
            : 0f;

        private void Awake()
        {
            EnsureCooldownTimer();
            CacheReferences();
        }

        public void TickCooldown(float deltaTime)
        {
            GetCooldownTimer().Tick(deltaTime);
        }

        public bool TryCast(bool whileMoving)
        {
            CacheReferences();
            if (!IsReady || skillDefinition == null || vitals == null || animationController == null)
                return false;

            float manaCost = Mathf.Max(0f, skillDefinition.ManaCost);
            if (!vitals.TrySpendMana(manaCost))
                return false;

            if (!animationController.TryPlaySkillAttack(whileMoving))
            {
                vitals.RestoreMana(manaCost);
                return false;
            }

            float cooldownDuration = stats != null
                ? CharacterStatRules.GetCooldownDuration(stats, skillDefinition.Cooldown)
                : skillDefinition.Cooldown;
            GetCooldownTimer().Start(cooldownDuration);
            return true;
        }

        public void SetSkillDefinition(SkillDefinition definition)
        {
            skillDefinition = definition;
            GetCooldownTimer().Reset();
        }

        private CooldownTimer GetCooldownTimer()
        {
            EnsureCooldownTimer();
            return _cooldownTimer;
        }

        private void EnsureCooldownTimer()
        {
            if (_cooldownTimer == null)
                _cooldownTimer = new CooldownTimer();
        }

        private void CacheReferences()
        {
            var playerController = GetComponentInParent<PlayerController>();

            if (stats == null)
                stats = playerController != null
                    ? playerController.Stats
                    : GetComponentInChildren<CharacterStats>(true);
            if (vitals == null)
                vitals = playerController != null
                    ? playerController.Vitals
                    : GetComponentInChildren<CharacterVitals>(true);
            if (animationController == null)
                animationController = playerController != null
                    ? playerController.Animation
                    : GetComponentInChildren<PlayerAnimationController>(true);
            if (visualController == null && playerController != null)
                visualController = playerController.SkillVisuals;

            if (skillDefinition == null)
            {
                if (visualController != null)
                    skillDefinition = visualController.ConfiguredSkill;
            }
        }
    }
}
