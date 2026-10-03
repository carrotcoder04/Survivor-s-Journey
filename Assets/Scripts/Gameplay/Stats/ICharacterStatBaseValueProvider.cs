namespace Gameplay.Stats
{
    /// <summary>
    /// Supplies immutable base values to the runtime stat collection.
    /// </summary>
    public interface ICharacterStatBaseValueProvider
    {
        bool TryGetBaseValue(CharacterStatId statId, out float value);
    }
}
