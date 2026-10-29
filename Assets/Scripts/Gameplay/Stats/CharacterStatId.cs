namespace Gameplay.Stats
{
    /// <summary>
    /// Identifies a character stat without coupling gameplay code to a serialized field.
    /// Add a new value here, then provide its default in CharacterStatDefaults.
    /// </summary>
    public enum CharacterStatId
    {
        MaxHealth,
        MaxMana,
        Attack,
        Defense,
        CritRate,
        CritDamage,
        AttackSpeed,
        MoveSpeed,
        CooldownReduction,
        SkillDamage,
        ManaRegen,
        HealthRegen,
        LifeSteal,
        DodgeRate
    }
}
