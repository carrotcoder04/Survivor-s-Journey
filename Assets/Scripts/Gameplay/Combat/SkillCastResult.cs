namespace Gameplay.Combat
{
    /// <summary>
    /// Result produced by one authoritative skill execution.
    /// </summary>
    public readonly struct SkillCastResult
    {
        public bool Succeeded { get; }
        public CharacterVitals Target { get; }
        public DamageResult Damage { get; }

        public SkillCastResult(bool succeeded, CharacterVitals target, DamageResult damage)
        {
            Succeeded = succeeded;
            Target = target;
            Damage = damage;
        }
    }
}
