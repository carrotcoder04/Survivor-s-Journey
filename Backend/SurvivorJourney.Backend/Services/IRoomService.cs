using SurvivorJourney.Backend.Dtos;
using SurvivorJourney.Backend.Models;

namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Coordinates room state, provider allocation, and server lifecycle callbacks.
/// </summary>
public interface IRoomService
{
    Task<Room> CreateAsync(
        CreateRoomRequest request,
        AuthenticatedPlayer creator,
        CancellationToken cancellationToken);
    Task<Room?> GetAsync(string roomCode, CancellationToken cancellationToken);
    string CreateJoinTicket(Room room, AuthenticatedPlayer player, string requestedDisplayName);
    Task<ServerCallbackResult> ReportFusionStartingAsync(
        ServerFusionStartingRequest request,
        string serverToken,
        CancellationToken cancellationToken);
    Task<ServerCallbackResult> ReportFusionReadyAsync(
        ServerFusionReadyRequest request,
        string serverToken,
        CancellationToken cancellationToken);
    Task<ServerCallbackResult> ReportMatchStartedAsync(
        ServerMatchStartedRequest request,
        string serverToken,
        CancellationToken cancellationToken);
    Task<ServerCallbackResult> ReportEndedAsync(
        ServerEndedRequest request,
        string serverToken,
        CancellationToken cancellationToken);
    Task<ServerCallbackResult> ReportFailedAsync(
        ServerFailedRequest request,
        string serverToken,
        CancellationToken cancellationToken);
    Task RunCleanupAsync(CancellationToken cancellationToken);
}
