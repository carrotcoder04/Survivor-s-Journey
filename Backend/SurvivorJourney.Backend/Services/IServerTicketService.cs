using SurvivorJourney.Backend.Models;

namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Issues and validates HMAC tickets for local dedicated-server processes.
/// </summary>
public interface IServerTicketService
{
    string ValidationSecret { get; }
    string Create(ServerTicketClaims claims);
    bool IsValid(string ticket, string serverId, string roomCode, string serverSessionId);
}
