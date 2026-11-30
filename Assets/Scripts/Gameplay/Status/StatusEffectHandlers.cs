using System.Collections.Generic;
using Gameplay.Combat;
using UnityEngine;

namespace Gameplay
{
    /// <summary>Registry of every status effect handler, keyed by type.</summary>
    public static class StatusEffectHandlers
    {
        private static readonly Dictionary<StatusEffectType, IStatusEffectHandler> Handlers = Build(
            new StoredEffect(StatusEffectType.Slow),
            new StoredEffect(StatusEffectType.Stun),
            new StoredEffect(StatusEffectType.Taunt),
            new StoredEffect(StatusEffectType.DamageReduction),
            new StoredEffect(StatusEffectType.AttackUp),
            new ShieldEffect(),
            new HealEffect(),
            new DamageOverTimeEffect(),
            new KnockbackEffect(),
            new PullEffect());

        public static IStatusEffectHandler Get(StatusEffectType type)
        {
            return Handlers.TryGetValue(type, out IStatusEffectHandler handler) ? handler : null;
        }

        private static Dictionary<StatusEffectType, IStatusEffectHandler> Build(params IStatusEffectHandler[] handlers)
        {
            var map = new Dictionary<StatusEffectType, IStatusEffectHandler>();
            foreach (IStatusEffectHandler handler in handlers)
                map[handler.Type] = handler;
            return map;
        }
    }

    /// <summary>Base with no-op callbacks so each handler only overrides what it needs.</summary>
    public abstract class StatusEffectHandler : IStatusEffectHandler
    {
        public abstract StatusEffectType Type { get; }

        public virtual void OnApply(CharacterStatus status, ref CharacterStatus.StatusEntry entry, StatusEffectSpec spec, Vector2 hitCenter, float sourceSkillPower)
        {
        }

        public virtual void OnTick(CharacterStatus status, ref CharacterStatus.StatusEntry entry, float deltaTime)
        {
        }
    }

    /// <summary>
    /// Effects that only need to be stored: CharacterStatus' queries read them (Slow, Stun, Taunt,
    /// DamageReduction, AttackUp).
    /// </summary>
    public sealed class StoredEffect : StatusEffectHandler
    {
        private readonly StatusEffectType _type;

        public StoredEffect(StatusEffectType type)
        {
            _type = type;
        }

        public override StatusEffectType Type => _type;
    }

    /// <summary>Shield worth magnitude x the receiver's max health; a stronger one replaces a weaker one.</summary>
    public sealed class ShieldEffect : StatusEffectHandler
    {
        public override StatusEffectType Type => StatusEffectType.Shield;

        public override void OnApply(CharacterStatus status, ref CharacterStatus.StatusEntry entry, StatusEffectSpec spec, Vector2 hitCenter, float sourceSkillPower)
        {
            float amount = status.Vitals != null ? spec.magnitude * status.Vitals.MaxHealth : 0f;
            status.ServerSetShield(Mathf.Max(status.ShieldRemaining, amount));
        }
    }

    /// <summary>Instant heal of magnitude x the receiver's max health.</summary>
    public sealed class HealEffect : StatusEffectHandler
    {
        public override StatusEffectType Type => StatusEffectType.Heal;

        public override void OnApply(CharacterStatus status, ref CharacterStatus.StatusEntry entry, StatusEffectSpec spec, Vector2 hitCenter, float sourceSkillPower)
        {
            if (status.Vitals == null)
                return;

            float healed = status.Vitals.Heal(spec.magnitude * status.Vitals.MaxHealth);
            // Match summary: the healer is the effect's source.
            Network.Photon.PlayerProgression.FindByObject(entry.Source)?.ServerRecordHealing(healed);
        }
    }

    /// <summary>magnitude x the source's skill power, as damage per second.</summary>
    public sealed class DamageOverTimeEffect : StatusEffectHandler
    {
        public override StatusEffectType Type => StatusEffectType.DamageOverTime;

        public override void OnTick(CharacterStatus status, ref CharacterStatus.StatusEntry entry, float deltaTime)
        {
            if (status.Vitals == null)
                return;

            bool wasAlive = !status.Vitals.IsDead;
            float dealt = status.Vitals.ApplyDamage(entry.Magnitude * entry.Power * deltaTime);
            // Match summary: burn / poison from a player counts as their damage (and their kill).
            if (dealt > 0f && Network.Photon.PlayerProgression.FindOwner(status.Vitals) == null)
                Network.Photon.PlayerProgression.FindByObject(entry.Source)?.ServerRecordDamage(dealt, wasAlive && status.Vitals.IsDead);
        }
    }

    /// <summary>Instant push of magnitude world units away from the hit center.</summary>
    public sealed class KnockbackEffect : StatusEffectHandler
    {
        public override StatusEffectType Type => StatusEffectType.Knockback;

        public override void OnApply(CharacterStatus status, ref CharacterStatus.StatusEntry entry, StatusEffectSpec spec, Vector2 hitCenter, float sourceSkillPower)
        {
            Vector2 away = status.Position - hitCenter;
            Vector2 direction = away.sqrMagnitude > 0.000001f ? away.normalized : Vector2.right;
            status.ServerDisplace(direction * spec.magnitude);
        }
    }

    /// <summary>Instant pull of up to magnitude world units toward the hit center (never past it).</summary>
    public sealed class PullEffect : StatusEffectHandler
    {
        public override StatusEffectType Type => StatusEffectType.Pull;

        public override void OnApply(CharacterStatus status, ref CharacterStatus.StatusEntry entry, StatusEffectSpec spec, Vector2 hitCenter, float sourceSkillPower)
        {
            Vector2 toCenter = hitCenter - status.Position;
            status.ServerDisplace(Vector2.ClampMagnitude(toCenter, spec.magnitude));
        }
    }
}
