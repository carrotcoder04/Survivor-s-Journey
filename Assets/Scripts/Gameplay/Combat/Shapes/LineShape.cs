using UnityEngine;

namespace Gameplay.Combat.Shapes
{
    /// <summary>Straight strip from the skill pivot along the aim that pierces every hostile in it.</summary>
    public sealed class LineShape : SkillHitShapeBase
    {
        public override SkillHitShape Shape => SkillHitShape.Line;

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
            float halfLength = skill.LineLength * 0.5f;
            float halfWidth = skill.LineWidth * 0.5f;
            Vector2 middle = context.Origin + context.Aim * halfLength;
            float radius = Mathf.Sqrt(halfLength * halfLength + halfWidth * halfWidth);
            context.Caster.CollectTargets(skill, middle, radius, Targets);
            Targets.RemoveAll(target => !SkillShapeRules.IsInLine(
                context.Origin, context.Aim, target.transform.position, skill.LineLength, skill.LineWidth));
        }
    }
}
