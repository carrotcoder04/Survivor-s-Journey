using UnityEngine;

namespace Gameplay.Data
{
    /// <summary>
    /// A hero's fixed kit: one basic attack and exactly four skills.
    /// Skill 1 is owned from Lv1; Skill 2/3 unlock at the MatchConfig milestones; Skill 4 is the Ultimate.
    /// </summary>
    [CreateAssetMenu(fileName = "HeroDefinition", menuName = "Gameplay/Heroes/Hero Definition")]
    public sealed class HeroDefinition : ScriptableObject
    {
        public const int SkillCount = 4;

        [SerializeField] private string heroName = "Hero";
        [SerializeField] private SkillDefinition basicAttack;
        [SerializeField] private SkillDefinition[] skills = new SkillDefinition[SkillCount];

        public string HeroName => heroName;
        public SkillDefinition BasicAttack => basicAttack;

        /// <summary>Slot 0 = basic attack, 1..4 = skills.</summary>
        public SkillDefinition GetSkillForSlot(int combatSlot)
        {
            if (combatSlot == 0)
                return basicAttack;

            int index = combatSlot - 1;
            return skills != null && index >= 0 && index < skills.Length ? skills[index] : null;
        }

        private void OnValidate()
        {
            if (skills == null || skills.Length != SkillCount)
                System.Array.Resize(ref skills, SkillCount);
        }
    }
}
