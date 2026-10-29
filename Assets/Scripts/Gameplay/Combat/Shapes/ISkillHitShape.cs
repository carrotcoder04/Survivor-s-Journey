using System.Collections.Generic;
using UnityEngine;

namespace Gameplay.Combat.Shapes
{
    /// <summary>
    /// Server-side behaviour of one SkillHitShape. Add a shape by adding an enum value, one class deriving from
    /// <see cref="SkillHitShapeBase"/> and one line in <see cref="SkillHitShapes"/>; the caster stays unchanged.
    /// The caster spends mana, applies Self Effects and waits Hit Delay before calling <see cref="Begin"/>.
    /// </summary>
    public interface ISkillHitShape
    {
        SkillHitShape Shape { get; }

        /// <summary>Checked before mana is spent (Requires Target). False rejects the cast.</summary>
        bool CanBegin(SkillCastContext context);

        /// <summary>First hit (or start of a lasting effect).</summary>
        void Begin(SkillCastContext context);

        /// <returns>True when the shape is finished and can be dropped.</returns>
        bool Tick(SkillCastContext context, float deltaTime);
    }

    /// <summary>Per-cast state handed to a shape; lives until the shape finishes.</summary>
    public sealed class SkillCastContext
    {
        public CharacterSkillCaster Caster;
        public SkillDefinition Skill;
        public float LevelMultiplier;
        /// <summary>Normalized aim (or facing).</summary>
        public Vector2 Aim;
        /// <summary>Skill pivot (SkillPos' parent) at cast time.</summary>
        public Vector2 Origin;
        /// <summary>Where the skill lands (ground target spot, aimed hit center or anchor).</summary>
        public Vector2 HitCenter;

        public float DelayLeft;
        public bool Started;
        public float Elapsed;
        public float NextTickAt;
        public int Step;
        public CharacterVitals Current;
        public Vector2 CurrentPosition;
        public readonly HashSet<CharacterVitals> Hit = new HashSet<CharacterVitals>();
    }

    public abstract class SkillHitShapeBase : ISkillHitShape
    {
        protected readonly List<CharacterVitals> Targets = new List<CharacterVitals>();

        public abstract SkillHitShape Shape { get; }

        public virtual bool CanBegin(SkillCastContext context)
        {
            return true;
        }

        public abstract void Begin(SkillCastContext context);

        public virtual bool Tick(SkillCastContext context, float deltaTime)
        {
            return true;
        }

        protected static bool IsAlive(CharacterVitals target)
        {
            return target != null && target.Object != null && target.Object.IsValid && !target.IsDead;
        }
    }
}
