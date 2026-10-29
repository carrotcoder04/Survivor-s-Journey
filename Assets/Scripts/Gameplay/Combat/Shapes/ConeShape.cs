namespace Gameplay.Combat.Shapes
{
    /// <summary>Fan in front of the caster: every hostile within Hit Radius and Cone Angle of the aim.</summary>
    public sealed class ConeShape : SkillHitShapeBase
    {
        public override SkillHitShape Shape => SkillHitShape.Cone;

        public override bool CanBegin(SkillCastContext context)
        {
            if (!context.Skill.RequiresTarget)
                return true;

            Collect(context);
            return Targets.Count > 0;
        }

        public override void Begin(SkillCastContext context)
        {
            Collect(context);
            context.Caster.HitTargets(context, Targets, context.Origin);
        }

        private void Collect(SkillCastContext context)
        {
            SkillDefinition skill = context.Skill;
            context.Caster.CollectTargets(skill, context.Origin, skill.HitRadius, Targets);
            Targets.RemoveAll(target => !SkillShapeRules.IsInCone(
                context.Origin, context.Aim, target.transform.position, skill.HitRadius, skill.ConeAngle));
        }
    }
}
