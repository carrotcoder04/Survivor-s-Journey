using UnityEngine;

namespace Gameplay.Combat.Shapes
{
    /// <summary>
    /// Turret on the hit center that stays for Zone Duration. Every Zone Tick Interval the server picks the closest hostile
    /// within Turret Range and fires a projectile at it; with nobody in range it keeps waiting, ready to shoot.
    /// Clients only draw the shots (CharacterSkillCaster.TurretShotFired), so the target is always the server's choice.
    /// </summary>
    public sealed class TurretShape : SkillHitShapeBase
    {
        public override SkillHitShape Shape => SkillHitShape.Turret;

        public override void Begin(SkillCastContext context)
        {
            context.NextTickAt = 0f;
        }

        public override bool Tick(SkillCastContext context, float deltaTime)
        {
            SkillDefinition skill = context.Skill;
            context.Elapsed += deltaTime;
            if (context.Elapsed >= skill.ZoneDuration)
                return true;

            if (context.Elapsed < context.NextTickAt || !TryFindTarget(context, out Vector2 direction))
                return false;

            context.Caster.FireTurretShot(context, direction);
            context.NextTickAt = context.Elapsed + skill.ZoneTickInterval;
            return false;
        }

        private bool TryFindTarget(SkillCastContext context, out Vector2 direction)
        {
            direction = Vector2.zero;
            context.Caster.CollectTargets(context.Skill, context.HitCenter, context.Skill.TurretRange, Targets);

            float bestSqrDistance = float.PositiveInfinity;
            foreach (CharacterVitals target in Targets)
            {
                Vector2 offset = (Vector2)target.transform.position - context.HitCenter;
                if (offset.sqrMagnitude >= bestSqrDistance)
                    continue;

                bestSqrDistance = offset.sqrMagnitude;
                direction = offset;
            }

            if (float.IsPositiveInfinity(bestSqrDistance))
                return false;

            direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.right;
            return true;
        }
    }
}
