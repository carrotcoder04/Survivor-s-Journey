using SurvivorJourney.Backend.Models;

namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Issues short-lived room admission tickets. Allocated servers only receive keys derived for
/// their own room/session, never the backend's signing secret.
/// </summary>
public interface IRoomJoinTicketService
{
    bool IsConfigured { get; }
    IReadOnlyList<JoinTicketSigningKey> GetServerValidationKeys(string roomCode, string serverSessionId);
    string Create(RoomJoinTicketClaims claims, TimeSpan lifetime);
}
