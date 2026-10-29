namespace Gameplay.Combat.Shapes
{
    /// <summary>
    /// Area at the hit center that stays for Zone Duration and hits every hostile inside Hit Radius once per
    /// Zone Tick Interval (the first hit lands at once).
    /// </summary>
    public sealed class ZoneShape : SkillHitShapeBase
    {
        public override SkillHitShape Shape => SkillHitShape.Zone;

        public override void Begin(SkillCastContext context)
        {
            HitInside(context);
            context.NextTickAt = context.Skill.ZoneTickInterval;
        }

        public override bool Tick(SkillCastContext context, float deltaTime)
        {
            SkillDefinition skill = context.Skill;
            context.Elapsed += deltaTime;
            while (context.Elapsed >= context.NextTickAt && context.NextTickAt < skill.ZoneDuration)
            {
                HitInside(context);
                context.NextTickAt += skill.ZoneTickInterval;
            }

            return context.Elapsed >= skill.ZoneDuration;
        }

        private void HitInside(SkillCastContext context)
        {
            context.Caster.CollectTargets(context.Skill, context.HitCenter, context.Skill.HitRadius, Targets);
            context.Caster.HitTargets(context, Targets, context.HitCenter);
        }
    }
}
