namespace Gameplay.Combat
{
    /// <summary>
    /// Whether a single-target attack may hit the enemy the player selected instead of the closest one.
    /// </summary>
    public static class AttackTargetRules
    {
        public static bool CanUseSelected(bool exists, bool alive, bool hostile, float sqrDistance, float hitRadius)
        {
            return exists && alive && hostile && sqrDistance <= hitRadius * hitRadius;
        }
    }
}
