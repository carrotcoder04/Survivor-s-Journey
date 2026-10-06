namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Represents an allocation failure that has already been persisted on the room.
/// </summary>
public sealed class RoomAllocationException : Exception
{
    public RoomAllocationException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
