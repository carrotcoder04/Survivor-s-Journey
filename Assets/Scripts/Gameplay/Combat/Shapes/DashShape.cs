namespace Gameplay.Combat.Shapes
{
    /// <summary>
    /// The caster dashes Dash Distance along the aim over Dash Duration (PlayerMovement moves the body) and
    /// every hostile within Hit Radius of the body on the way is hit once.
    /// </summary>
    public sealed class DashShape : SkillHitShapeBase
    {
        public override SkillHitShape Shape => SkillHitShape.Dash;

        public override void Begin(SkillCastContext context)
        {
            SkillDefinition skill = context.Skill;
            context.Caster.Movement?.ServerStartDash(context.Aim, skill.DashDistance, skill.DashDuration);
            HitAroundBody(context);
        }

        public override bool Tick(SkillCastContext context, float deltaTime)
        {
            context.Elapsed += deltaTime;
            HitAroundBody(context);

            // Movement can be cut short (stun); the dash ends with it.
            bool dashing = context.Caster.Movement != null && context.Caster.Movement.IsDashing;
            return !dashing || context.Elapsed >= context.Skill.DashDuration;
        }

        private void HitAroundBody(SkillCastContext context)
        {
            context.Caster.CollectTargets(context.Skill, context.Caster.BodyPosition, context.Skill.HitRadius, Targets);
            Targets.RemoveAll(target => context.Hit.Contains(target));
            foreach (CharacterVitals target in Targets)
                context.Hit.Add(target);

            context.Caster.HitTargets(context, Targets, context.Caster.BodyPosition);
        }
    }
}
