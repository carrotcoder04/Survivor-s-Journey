using System.Collections.Generic;

namespace Gameplay.Combat.Shapes
{
    /// <summary>
    /// Registry of every hit shape, keyed by SkillHitShape. Shapes keep only scratch lists, so one instance
    /// serves every caster (the server simulates one tick at a time).
    /// </summary>
    public static class SkillHitShapes
    {
        private static readonly Dictionary<SkillHitShape, ISkillHitShape> Shapes = Build(
            new ConeShape(),
            new LineShape(),
            new DashShape(),
            new ZoneShape(),
            new BounceShape(),
            new SelfShape(),
            new TurretShape());

        public static ISkillHitShape Get(SkillHitShape shape)
        {
            return Shapes.TryGetValue(shape, out ISkillHitShape handler) ? handler : null;
        }

        private static Dictionary<SkillHitShape, ISkillHitShape> Build(params ISkillHitShape[] shapes)
        {
            var map = new Dictionary<SkillHitShape, ISkillHitShape>();
            foreach (ISkillHitShape shape in shapes)
                map[shape.Shape] = shape;
            return map;
        }
    }
}
