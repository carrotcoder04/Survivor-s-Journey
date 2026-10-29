using System.Collections.Generic;
using UnityEngine;

namespace Gameplay.Combat.Shapes
{
    /// <summary>
    /// Hits the selected / closest hostile near the hit center, then jumps to the closest one it has not hit
    /// within Bounce Radius, Bounce Count times, one jump every <see cref="JumpInterval"/> seconds.
    /// </summary>
    public sealed class BounceShape : SkillHitShapeBase
    {
        public const float JumpInterval = 0.1f;

        private readonly List<Vector2> _positions = new List<Vector2>();
        private readonly List<bool> _alreadyHit = new List<bool>();
        private readonly List<CharacterVitals> _single = new List<CharacterVitals>(1);

        public override SkillHitShape Shape => SkillHitShape.Bounce;

        public override bool CanBegin(SkillCastContext context)
        {
            return !context.Skill.RequiresTarget || context.Caster.ResolveFirstTarget(context.Skill, context.HitCenter) != null;
        }

        public override void Begin(SkillCastContext context)
        {
            CharacterVitals first = context.Caster.ResolveFirstTarget(context.Skill, context.HitCenter);
            if (first == null)
            {
                context.Step = int.MaxValue;
                return;
            }

            Strike(context, first);
            context.NextTickAt = JumpInterval;
        }

        public override bool Tick(SkillCastContext context, float deltaTime)
        {
            if (context.Step >= context.Skill.BounceCount)
                return true;

            context.Elapsed += deltaTime;
            if (context.Elapsed < context.NextTickAt)
                return false;

            // A target that died or despawned still marks where the bounce continues from.
            Vector2 from = IsAlive(context.Current) ? (Vector2)context.Current.transform.position : context.CurrentPosition;
            context.Caster.CollectTargets(context.Skill, from, context.Skill.BounceRadius, Targets);
            _positions.Clear();
            _alreadyHit.Clear();
            foreach (CharacterVitals target in Targets)
            {
                _positions.Add(target.transform.position);
                _alreadyHit.Add(context.Hit.Contains(target));
            }

            int next = SkillShapeRules.NextBounceTarget(from, _positions, _alreadyHit, context.Skill.BounceRadius);
            if (next < 0)
                return true;

            Strike(context, Targets[next]);
            context.Step++;
            context.NextTickAt += JumpInterval;
            return context.Step >= context.Skill.BounceCount;
        }

        private void Strike(SkillCastContext context, CharacterVitals target)
        {
            context.Hit.Add(target);
            context.Current = target;
            context.CurrentPosition = target.transform.position;
            _single.Clear();
            _single.Add(target);
            context.Caster.HitTargets(context, _single, context.CurrentPosition);
        }
    }
}
