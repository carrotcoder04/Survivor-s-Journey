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
    Task<JoinTicketResult> CreateJoinTicketAsync(
        string roomCode,
        AuthenticatedPlayer player,
        string requestedDisplayName,
        CancellationToken cancellationToken);
    Task<ServerCallbackResult> ReportFusionStartingAsync(
        ServerFusionStartingRequest request,
        string serverCredential,
        CancellationToken cancellationToken);
    Task<ServerCallbackResult> ReportFusionReadyAsync(
        ServerFusionReadyRequest request,
        string serverCredential,
        CancellationToken cancellationToken);
    Task<ServerCallbackResult> ReportPlayersAsync(
        ServerPlayersRequest request,
        string serverCredential,
        CancellationToken cancellationToken);
    Task<ServerCallbackResult> ReportMatchStartedAsync(
        ServerMatchStartedRequest request,
        string serverCredential,
        CancellationToken cancellationToken);
    Task<ServerCallbackResult> ReportEndedAsync(
        ServerEndedRequest request,
        string serverCredential,
        CancellationToken cancellationToken);
    Task<ServerCallbackResult> ReportFailedAsync(
        ServerFailedRequest request,
        string serverCredential,
        CancellationToken cancellationToken);
    Task RunCleanupAsync(CancellationToken cancellationToken);
}
