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
}
