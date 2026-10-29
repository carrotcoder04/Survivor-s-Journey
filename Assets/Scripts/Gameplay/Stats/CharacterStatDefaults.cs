namespace Gameplay.Stats
{
    /// <summary>
    /// Safe fallback values used when a character has no profile assigned.
    /// </summary>
    public static class CharacterStatDefaults
    {
        public static float Get(CharacterStatId statId)
        {
            switch (statId)
            {
                case CharacterStatId.MaxHealth:
                    return 100f;
                case CharacterStatId.MaxMana:
                    return 100f;
                case CharacterStatId.Attack:
                    return 10f;
                case CharacterStatId.Defense:
                    return 5f;
                case CharacterStatId.CritRate:
                    return 0.05f;
                case CharacterStatId.CritDamage:
                    return 1.5f;
                case CharacterStatId.AttackSpeed:
                    return 1f;
                case CharacterStatId.MoveSpeed:
                    return 1.5f;
                case CharacterStatId.CooldownReduction:
                    return 0f;
                case CharacterStatId.SkillDamage:
                    return 1f;
                case CharacterStatId.ManaRegen:
                    // Mana per second. Temporary prototype value until balancing data exists.
                    return 4f;
                case CharacterStatId.HealthRegen:
                case CharacterStatId.LifeSteal:
                case CharacterStatId.DodgeRate:
                    return 0f;
                default:
                    return 0f;
            }
        }
    }
}
