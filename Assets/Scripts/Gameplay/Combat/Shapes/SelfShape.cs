namespace Gameplay.Combat.Shapes
{
    /// <summary>No targets: the caster already applied the skill's Self Effects when the cast succeeded.</summary>
    public sealed class SelfShape : SkillHitShapeBase
    {
        public override SkillHitShape Shape => SkillHitShape.Self;

        public override void Begin(SkillCastContext context)
        {
        }
    }
}
