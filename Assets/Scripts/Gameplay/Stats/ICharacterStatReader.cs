namespace Gameplay.Stats
{
    /// <summary>
    /// Read-only stat contract used by rules and gameplay services.
    /// </summary>
    public interface ICharacterStatReader
    {
        float GetValue(CharacterStatId statId);
    }
}
