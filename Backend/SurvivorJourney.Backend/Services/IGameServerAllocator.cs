using SurvivorJourney.Backend.Models;

namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Allocates one dedicated server instance for a room without exposing provider details to room logic.
/// </summary>
public interface IGameServerAllocator
{
    Task<GameServerAllocationResult> AllocateAsync(
        GameServerAllocationRequest request,
        CancellationToken cancellationToken);

    /// <summary>
    /// Releases the allocation associated with a completed or failed room.
    /// Implementations must treat repeated release requests as successful.
    /// </summary>
    Task ReleaseAsync(
        string serverSessionId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns false when the provider knows the allocation is gone (for example the local process
    /// exited), true while it is running, and null when the provider cannot tell.
    /// </summary>
    bool? IsAllocationRunning(string serverSessionId);
}
