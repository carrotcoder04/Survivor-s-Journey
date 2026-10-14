using SurvivorJourney.Backend.Models;

namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Issues short-lived room admission tickets and exposes the validation secret only to allocated servers.
/// </summary>
public interface IRoomJoinTicketService
{
    bool IsConfigured { get; }
    IReadOnlyList<JoinTicketSigningKey> GetServerValidationKeys();
    string Create(RoomJoinTicketClaims claims, TimeSpan lifetime);
}
