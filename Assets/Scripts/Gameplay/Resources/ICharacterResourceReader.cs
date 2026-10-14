namespace Gameplay.Resources
{
    /// <summary>
    /// Read-only view of a mutable resource pool.
    /// </summary>
    public interface ICharacterResourceReader
    {
        float Maximum { get; }
        float Current { get; }
        float Ratio { get; }
        bool IsEmpty { get; }
    }
}
