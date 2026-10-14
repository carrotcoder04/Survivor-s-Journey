using System.Text.Json;
using Microsoft.Extensions.Options;
using SurvivorJourney.Backend.Configuration;
using SurvivorJourney.Backend.Domain.Rooms;
using SurvivorJourney.Backend.Dtos;
using SurvivorJourney.Backend.Models;
using SurvivorJourney.Backend.Repositories;

namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Owns the room lifecycle from allocation request through trusted dedicated-server callbacks.
/// </summary>
public sealed class RoomService : IRoomService
{
    private const int MaximumRoomCodeAttempts = 32;
    private const int MaximumUserIdLength = 64;
    private const int MaximumRewardItemsPerPlayer = 64;

    private static readonly HashSet<string> AllowedOutcomes = new(StringComparer.Ordinal)
    {
        "Victory",
        "Defeat",
        "Aborted"
    };

    private readonly IRoomRepository _repository;
    private readonly IRoomLifecycle _roomLifecycle;
    private readonly IGameServerAllocator _allocator;
    private readonly IRoomCodeGenerator _roomCodeGenerator;
    private readonly IServerCallbackTokenFactory _callbackTokenFactory;
    private readonly IRoomJoinTicketService _joinTicketService;
    private readonly IPhotonRegionMapper _regionMapper;
    private readonly TimeProvider _timeProvider;
    private readonly GameServerOptions _options;
    private readonly ILogger<RoomService> _logger;
    private readonly JsonSerializerOptions _sessionCookieJsonOptions = new(JsonSerializerDefaults.Web);

    public RoomService(
        IRoomRepository repository,
        IRoomLifecycle roomLifecycle,
        IGameServerAllocator allocator,
        IRoomCodeGenerator roomCodeGenerator,
        IServerCallbackTokenFactory callbackTokenFactory,
        IRoomJoinTicketService joinTicketService,
        IPhotonRegionMapper regionMapper,
        TimeProvider timeProvider,
        IOptions<GameServerOptions> options,
        ILogger<RoomService> logger)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(roomLifecycle);
        ArgumentNullException.ThrowIfNull(allocator);
        ArgumentNullException.ThrowIfNull(roomCodeGenerator);
        ArgumentNullException.ThrowIfNull(callbackTokenFactory);
        ArgumentNullException.ThrowIfNull(joinTicketService);
        ArgumentNullException.ThrowIfNull(regionMapper);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);
        _repository = repository;
        _roomLifecycle = roomLifecycle;
        _allocator = allocator;
        _roomCodeGenerator = roomCodeGenerator;
        _callbackTokenFactory = callbackTokenFactory;
        _joinTicketService = joinTicketService;
        _regionMapper = regionMapper;
        _timeProvider = timeProvider;
        _options = options.Value;
        _logger = logger;
    }

    private DateTimeOffset Now => _timeProvider.GetUtcNow();

    public async Task<Room> CreateAsync(
        CreateRoomRequest request,
        AuthenticatedPlayer creator,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(creator);
        string creatorUserId = NormalizeRequired(creator.UserId, "userId");
        string hostingRegion = NormalizePreferredRegion(request.PreferredRegion);
        if (!_regionMapper.TryMap(hostingRegion, out string photonRegion))
        {
            throw new ArgumentException(
                $"No Photon region mapping is configured for server region '{hostingRegion}'.",
                nameof(request));
        }

        // The credential is created before the room becomes visible so that a server callback
        // that races the allocation response can already be authenticated.
        string callbackCredential = _callbackTokenFactory.Create();
        Room room = await CreatePendingRoomAsync(
            creatorUserId,
            photonRegion,
            _callbackTokenFactory.Hash(callbackCredential),
            cancellationToken);
        _logger.LogInformation("[ROOM] Created {RoomCode} for player {PlayerId}.", room.RoomCode, creatorUserId);

        try
        {
            GameServerSessionMetadata metadata = new()
            {
                RoomCode = room.RoomCode,
                PhotonRegion = room.PhotonRegion,
                ServerId = room.ServerId,
                ServerSessionId = room.ServerSessionId,
                BackendBaseUrl = NormalizeBackendBaseUrl(),
                ServerCallbackCredential = callbackCredential,
                JoinTicketSigningKeys = _joinTicketService.GetServerValidationKeys(room.RoomCode, room.ServerSessionId),
                MaxPlayers = room.MaxPlayers,
                EmptyRoomTimeoutSeconds = _options.EmptyRoomTimeoutSeconds,
                JoinTicketLifetimeSeconds = GetJoinTicketLifetimeSeconds()
            };
            GameServerAllocationRequest allocationRequest = new()
            {
                ServerSessionId = room.ServerSessionId,
                PreferredPhotonRegion = room.PhotonRegion,
                SessionCookie = JsonSerializer.Serialize(metadata, _sessionCookieJsonOptions),
                Metadata = metadata,
                InitialPlayers = [room.CreatorUserId]
            };

            _logger.LogInformation("[ALLOCATOR] Starting ServerId={ServerId} for room {RoomCode}.", room.ServerId, room.RoomCode);
            GameServerAllocationResult allocation = await _allocator.AllocateAsync(allocationRequest, cancellationToken);
            if (!string.Equals(allocation.SessionId, room.ServerSessionId, StringComparison.Ordinal))
                throw new InvalidOperationException("The hosting provider returned an allocation for a different session.");

            if (!string.Equals(allocation.Region, room.PhotonRegion, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "The server selected a region that does not match the requested Photon region.");
            }

            Room? updatedRoom = await _repository.UpdateAsync(
                room.RoomCode,
                storedRoom =>
                {
                    // An allocated process can report FusionStarting/Ready (or even a failure)
                    // before AllocateAsync returns. Preserve that trusted state and its reason.
                    if (_roomLifecycle.CanTransition(storedRoom.Status, RoomStatus.ServerStarting))
                        storedRoom.Status = RoomStatus.ServerStarting;

                    storedRoom.WorkerId = allocation.VmId;
                    storedRoom.ServerPublicIp = allocation.PublicIpAddress;
                    storedRoom.ServerPort = allocation.Port;
                },
                cancellationToken);

            if (updatedRoom == null)
                throw new InvalidOperationException("The room disappeared before its allocation could be stored.");

            _logger.LogInformation(
                "Room {RoomCode} allocation accepted in {PhotonRegion}.",
                updatedRoom.RoomCode,
                updatedRoom.PhotonRegion);
            return updatedRoom;
        }
        catch (OperationCanceledException)
        {
            await MarkRoomFailedAsync(room.RoomCode, "AllocationCancelled", CancellationToken.None);
            throw;
        }
        catch (Exception exception)
        {
            await MarkRoomFailedAsync(room.RoomCode, "ServerAllocationFailed", CancellationToken.None);
            _logger.LogError(exception, "Dedicated server allocation failed for room {RoomCode}.", room.RoomCode);
            throw new RoomAllocationException("Dedicated server allocation failed.", exception);
        }
    }

    public Task<Room?> GetAsync(string roomCode, CancellationToken cancellationToken)
    {
        return _repository.GetAsync(NormalizeRoomCode(roomCode), cancellationToken);
    }

    public async Task<JoinTicketResult> CreateJoinTicketAsync(
        string roomCode,
        AuthenticatedPlayer player,
        string requestedDisplayName,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(player);
        string userId = NormalizeRequired(player.UserId, "userId");
        string displayName = NormalizeDisplayName(requestedDisplayName);
        roomCode = NormalizeRoomCode(roomCode);
        if (roomCode.Length == 0)
            return JoinTicketResult.Failed(JoinTicketStatus.RoomNotFound);

        int lifetimeSeconds = GetJoinTicketLifetimeSeconds();
        JoinTicketStatus status = JoinTicketStatus.RoomNotFound;
        Room? room = await _repository.UpdateAsync(
            roomCode,
            storedRoom =>
            {
                status = ReserveSeat(storedRoom, userId, Now, lifetimeSeconds);
            },
            cancellationToken);

        if (room == null)
            return JoinTicketResult.Failed(JoinTicketStatus.RoomNotFound);

        if (status != JoinTicketStatus.Issued)
        {
            _logger.LogInformation(
                "[ROOM] Join ticket for {RoomCode} refused for player {PlayerId}: {Status}.",
                room.RoomCode,
                userId,
                status);
            return JoinTicketResult.Failed(status);
        }

        string ticket = _joinTicketService.Create(
            new RoomJoinTicketClaims
            {
                KeyId = string.Empty,
                RoomCode = room.RoomCode,
                ServerSessionId = room.ServerSessionId,
                UserId = userId,
                DisplayName = displayName,
                Nonce = string.Empty
            },
            TimeSpan.FromSeconds(lifetimeSeconds));
        return new JoinTicketResult
        {
            Status = JoinTicketStatus.Issued,
            Ticket = ticket,
            PhotonRegion = room.PhotonRegion
        };
    }

    /// <summary>
    /// Capacity rule: connected users (reported by the server) plus unexpired reservations
    /// may not exceed MaxPlayers. A user who already holds a seat can always get a fresh ticket.
    /// The dedicated server re-checks capacity on connect, so this is a first gate, not the only one.
    /// </summary>
    internal static JoinTicketStatus ReserveSeat(Room room, string userId, DateTimeOffset now, int lifetimeSeconds)
    {
        switch (room.Status)
        {
            case RoomStatus.Ready:
                break;
            case RoomStatus.InGame:
                return JoinTicketStatus.MatchStarted;
            case RoomStatus.Ended:
            case RoomStatus.Failed:
                return JoinTicketStatus.RoomClosed;
            default:
                return JoinTicketStatus.RoomNotReady;
        }

        foreach (string expiredUser in room.JoinReservations
                     .Where(entry => entry.Value <= now)
                     .Select(entry => entry.Key)
                     .ToArray())
        {
            room.JoinReservations.Remove(expiredUser);
        }

        HashSet<string> occupiedBy = new(room.ConnectedUserIds, StringComparer.Ordinal);
        occupiedBy.UnionWith(room.JoinReservations.Keys);
        if (!occupiedBy.Contains(userId) && occupiedBy.Count >= room.MaxPlayers)
            return JoinTicketStatus.RoomFull;

        if (!room.ConnectedUserIds.Contains(userId, StringComparer.Ordinal))
            room.JoinReservations[userId] = now.AddSeconds(lifetimeSeconds);

        return JoinTicketStatus.Issued;
    }

    public Task<ServerCallbackResult> ReportFusionStartingAsync(
        ServerFusionStartingRequest request,
        string serverCredential,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return TransitionFromServerAsync(
            request.RoomCode,
            request.ServerId,
            request.ServerSessionId,
            serverCredential,
            RoomStatus.FusionStarting,
            null,
            cancellationToken);
    }

    public Task<ServerCallbackResult> ReportFusionReadyAsync(
        ServerFusionReadyRequest request,
        string serverCredential,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return TransitionFromServerAsync(
            request.RoomCode,
            request.ServerId,
            request.ServerSessionId,
            serverCredential,
            RoomStatus.Ready,
            string.IsNullOrWhiteSpace(request.PhotonRegion) ? null : request.PhotonRegion.Trim(),
            cancellationToken);
    }

    public async Task<ServerCallbackResult> ReportPlayersAsync(
        ServerPlayersRequest request,
        string serverCredential,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        string roomCode = NormalizeRoomCode(request.RoomCode);
        Room? room = await _repository.GetAsync(roomCode, cancellationToken);
        if (room == null)
            return ServerCallbackResult.NotFound;

        if (!IsCallbackAuthorized(room, request.ServerId, request.ServerSessionId, serverCredential))
            return ServerCallbackResult.Unauthorized;

        List<string> reportedUsers = (request.UserIds ?? [])
            .Where(userId => !string.IsNullOrWhiteSpace(userId))
            .Select(userId => userId.Trim())
            .Where(userId => userId.Length <= MaximumUserIdLength)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (reportedUsers.Count > room.MaxPlayers)
            return ServerCallbackResult.InvalidState;

        Room? updatedRoom = await _repository.UpdateAsync(
            roomCode,
            storedRoom =>
            {
                // Late snapshots after the room closed are harmless and must not reopen seats.
                if (storedRoom.Status is RoomStatus.Ended or RoomStatus.Failed)
                    return;

                storedRoom.ConnectedUserIds = reportedUsers;
                foreach (string userId in reportedUsers)
                    storedRoom.JoinReservations.Remove(userId);
                storedRoom.ParticipantUserIds.UnionWith(reportedUsers);
            },
            cancellationToken);

        return updatedRoom == null ? ServerCallbackResult.NotFound : ServerCallbackResult.Accepted;
    }

    public Task<ServerCallbackResult> ReportMatchStartedAsync(
        ServerMatchStartedRequest request,
        string serverCredential,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return TransitionFromServerAsync(
            request.RoomCode,
            request.ServerId,
            request.ServerSessionId,
            serverCredential,
            RoomStatus.InGame,
            null,
            cancellationToken);
    }

    public Task<ServerCallbackResult> ReportEndedAsync(
        ServerEndedRequest request,
        string serverCredential,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return TransitionFromServerAsync(
            request.RoomCode,
            request.ServerId,
            request.ServerSessionId,
            serverCredential,
            RoomStatus.Ended,
            null,
            cancellationToken,
            NormalizeReason(request.Reason, "GameFinished"),
            request.Result);
    }

    public Task<ServerCallbackResult> ReportFailedAsync(
        ServerFailedRequest request,
        string serverCredential,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return TransitionFromServerAsync(
            request.RoomCode,
            request.ServerId,
            request.ServerSessionId,
            serverCredential,
            RoomStatus.Failed,
            null,
            cancellationToken,
            NormalizeReason(request.Reason, "ServerFailed"));
    }

    public async Task RunCleanupAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = Now;
        IReadOnlyCollection<Room> rooms = await _repository.GetAllAsync(cancellationToken);
        foreach (Room room in rooms)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string? failureReason = GetStuckRoomReason(room, now);
            if (failureReason != null)
            {
                _logger.LogWarning(
                    "[ROOM] Failing room {RoomCode} in {Status}: {Reason}.",
                    room.RoomCode,
                    room.Status,
                    failureReason);
                await MarkRoomFailedAsync(room.RoomCode, failureReason, cancellationToken);
                continue;
            }

            if (room.Status is RoomStatus.Ended or RoomStatus.Failed
                && now - room.UpdatedAt > TimeSpan.FromMinutes(_options.EndedRoomRetentionMinutes))
            {
                await _repository.RemoveAsync(room.RoomCode, cancellationToken);
                _logger.LogInformation("Removed expired room {RoomCode} from transient storage.", room.RoomCode);
            }
        }
    }

    /// <summary>
    /// Decides whether a non-terminal room is stuck. Every non-terminal status has a bound so a lost
    /// callback (crash, network failure) can never leave a room or its server allocation alive forever.
    /// </summary>
    internal string? GetStuckRoomReason(Room room, DateTimeOffset now)
    {
        if (room.Status is RoomStatus.Ended or RoomStatus.Failed)
            return null;

        if (_allocator.IsAllocationRunning(room.ServerSessionId) == false
            && now - room.UpdatedAt > TimeSpan.FromSeconds(Math.Max(0, _options.ServerProcessExitGraceSeconds)))
        {
            return "ServerProcessExited";
        }

        switch (room.Status)
        {
            case RoomStatus.Allocating
                when now - room.CreatedAt > TimeSpan.FromSeconds(_options.AllocationTimeoutSeconds):
                return "AllocationTimedOut";
            case RoomStatus.ServerStarting or RoomStatus.FusionStarting
                when now - room.UpdatedAt > TimeSpan.FromSeconds(_options.FusionStartupTimeoutSeconds):
                return "FusionStartupTimedOut";
            case RoomStatus.Ready
                when now - (room.ReadyAt ?? room.UpdatedAt) > TimeSpan.FromSeconds(_options.ReadyRoomTimeoutSeconds):
                return "ReadyTimedOut";
            case RoomStatus.InGame
                when now - (room.MatchStartedAt ?? room.UpdatedAt) > TimeSpan.FromMinutes(_options.InGameTimeoutMinutes):
                return "MatchTimedOut";
        }

        if (now > room.CallbackCredentialExpiresAt)
            return "ServerCredentialExpired";

        return null;
    }

    private async Task<Room> CreatePendingRoomAsync(
        string creatorUserId,
        string photonRegion,
        string callbackCredentialHash,
        CancellationToken cancellationToken)
    {
        for (int attempt = 0; attempt < MaximumRoomCodeAttempts; attempt++)
        {
            DateTimeOffset now = Now;
            Room room = new()
            {
                Id = Guid.NewGuid(),
                RoomCode = _roomCodeGenerator.Generate(),
                ServerSessionId = Guid.NewGuid().ToString("D"),
                CreatorUserId = creatorUserId,
                ServerAllocationId = Guid.NewGuid(),
                ServerId = Guid.NewGuid().ToString("N"),
                PhotonRegion = photonRegion,
                Status = RoomStatus.Allocating,
                MaxPlayers = _options.MaxPlayers,
                CallbackCredentialHash = callbackCredentialHash,
                CallbackCredentialExpiresAt = now.AddMinutes(Math.Max(1, _options.ServerCallbackCredentialLifetimeMinutes)),
                CreatedAt = now,
                UpdatedAt = now
            };

            if (await _repository.TryAddAsync(room, cancellationToken))
                return room;
        }

        throw new InvalidOperationException("Could not reserve a unique room code.");
    }

    private bool IsCallbackAuthorized(Room room, string serverId, string serverSessionId, string credential)
    {
        return string.Equals(room.ServerId, serverId, StringComparison.Ordinal)
            && string.Equals(room.ServerSessionId, serverSessionId, StringComparison.Ordinal)
            && Now <= room.CallbackCredentialExpiresAt
            && _callbackTokenFactory.Matches(room.CallbackCredentialHash, credential);
    }

    private async Task<ServerCallbackResult> TransitionFromServerAsync(
        string roomCode,
        string serverId,
        string serverSessionId,
        string serverCredential,
        RoomStatus nextStatus,
        string? reportedPhotonRegion,
        CancellationToken cancellationToken,
        string? reason = null,
        ServerMatchResultDto? matchResult = null)
    {
        roomCode = NormalizeRoomCode(roomCode);
        Room? room = await _repository.GetAsync(roomCode, cancellationToken);
        if (room == null)
            return ServerCallbackResult.NotFound;

        if (!IsCallbackAuthorized(room, serverId, serverSessionId, serverCredential))
            return ServerCallbackResult.Unauthorized;

        if (reportedPhotonRegion != null
            && !string.Equals(room.PhotonRegion, reportedPhotonRegion, StringComparison.OrdinalIgnoreCase))
        {
            return ServerCallbackResult.InvalidState;
        }

        ServerCallbackResult result = ServerCallbackResult.InvalidState;
        bool transitioned = false;
        Room? updatedRoom = await _repository.UpdateAsync(
            roomCode,
            storedRoom =>
            {
                // Repeated delivery of the same lifecycle step is accepted without side effects.
                if (storedRoom.Status == nextStatus)
                {
                    result = ServerCallbackResult.Accepted;
                    return;
                }

                if (!_roomLifecycle.CanTransition(storedRoom.Status, nextStatus))
                    return;

                storedRoom.Status = nextStatus;
                if (nextStatus is RoomStatus.Ended or RoomStatus.Failed)
                {
                    storedRoom.FailureReason = reason;
                    storedRoom.JoinReservations.Clear();
                    storedRoom.ConnectedUserIds.Clear();
                    if (nextStatus == RoomStatus.Ended && matchResult != null)
                        storedRoom.MatchResult = SanitizeMatchResult(storedRoom, matchResult);
                }

                SetLifecycleTimestamp(storedRoom, nextStatus, Now);
                transitioned = true;
                result = ServerCallbackResult.Accepted;
            },
            cancellationToken);

        if (updatedRoom == null)
            return ServerCallbackResult.NotFound;

        if (transitioned)
        {
            _logger.LogInformation(
                "[ROOM] {RoomCode} -> {Status}{Reason}.",
                roomCode,
                nextStatus,
                reason == null ? string.Empty : $" ({reason})");
        }

        if (transitioned && nextStatus is RoomStatus.Ended or RoomStatus.Failed)
            await ReleaseAfterServerShutdownGraceAsync(room.ServerSessionId);

        return result;
    }

    /// <summary>
    /// Records the server's result after shape validation. Rewards are only kept for users the
    /// server itself reported in the room, so a malformed report cannot credit outsiders.
    /// </summary>
    internal MatchResult? SanitizeMatchResult(Room room, ServerMatchResultDto dto)
    {
        string outcome = dto.Outcome?.Trim() ?? string.Empty;
        // Rooms that end before a match (empty lobby, everyone left) send an empty result object.
        if (outcome.Length == 0)
            return null;

        if (!AllowedOutcomes.Contains(outcome))
        {
            _logger.LogWarning("[ROOM] {RoomCode} reported unknown outcome; result ignored.", room.RoomCode);
            return null;
        }

        List<PlayerMatchReward> rewards = [];
        foreach (ServerPlayerRewardDto reward in dto.Rewards ?? [])
        {
            string userId = reward.UserId?.Trim() ?? string.Empty;
            if (!room.ParticipantUserIds.Contains(userId) || rewards.Any(existing => existing.UserId == userId))
            {
                _logger.LogWarning("[ROOM] {RoomCode} reported a reward for a non-participant; ignored.", room.RoomCode);
                continue;
            }

            rewards.Add(new PlayerMatchReward
            {
                UserId = userId,
                Gold = Math.Clamp(reward.Gold, 0, 1_000_000),
                Items = (reward.Items ?? [])
                    .Where(item => !string.IsNullOrWhiteSpace(item.Kind) && item.Amount > 0)
                    .Take(MaximumRewardItemsPerPlayer)
                    .Select(item => new RewardItem(
                        Truncate(item.Kind.Trim(), 32),
                        Truncate(item.Tier?.Trim() ?? string.Empty, 32),
                        Math.Min(item.Amount, 999)))
                    .ToList()
            });
        }

        return new MatchResult
        {
            Outcome = outcome,
            WavesCleared = Math.Max(0, dto.WavesCleared),
            TeamLevel = Math.Max(0, dto.TeamLevel),
            ReportedAt = Now,
            Rewards = rewards
        };
    }

    private async Task MarkRoomFailedAsync(string roomCode, string reason, CancellationToken cancellationToken)
    {
        bool transitioned = false;
        Room? updatedRoom = await _repository.UpdateAsync(
            roomCode,
            room =>
            {
                if (!_roomLifecycle.CanTransition(room.Status, RoomStatus.Failed))
                    return;

                room.Status = RoomStatus.Failed;
                room.FailureReason = reason;
                room.JoinReservations.Clear();
                room.ConnectedUserIds.Clear();
                SetLifecycleTimestamp(room, RoomStatus.Failed, Now);
                transitioned = true;
            },
            cancellationToken);

        if (transitioned && updatedRoom != null)
            await ReleaseAllocationAsync(updatedRoom.ServerSessionId, CancellationToken.None);
    }

    /// <summary>
    /// The server reported its own end and is shutting down: let it exit on its own (clients get a clean
    /// disconnect) and only force-release the allocation if it is still running after the grace period.
    /// Rooms failed by the backend itself (timeouts) are released immediately instead.
    /// </summary>
    private async Task ReleaseAfterServerShutdownGraceAsync(string serverSessionId)
    {
        int graceSeconds = Math.Max(0, _options.ServerShutdownGraceSeconds);
        if (graceSeconds == 0)
        {
            await ReleaseAllocationAsync(serverSessionId, CancellationToken.None);
            return;
        }

        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(graceSeconds));
            if (_allocator.IsAllocationRunning(serverSessionId) != false)
                await ReleaseAllocationAsync(serverSessionId, CancellationToken.None);
        });
    }

    private async Task ReleaseAllocationAsync(string serverSessionId, CancellationToken cancellationToken)
    {
        try
        {
            await _allocator.ReleaseAsync(serverSessionId, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(
                exception,
                "Failed to release dedicated-server allocation for session {ServerSessionId}.",
                serverSessionId);
        }
    }

    private static void SetLifecycleTimestamp(Room room, RoomStatus status, DateTimeOffset timestamp)
    {
        switch (status)
        {
            case RoomStatus.Ready:
                room.ReadyAt ??= timestamp;
                break;
            case RoomStatus.InGame:
                room.MatchStartedAt ??= timestamp;
                break;
            case RoomStatus.Ended:
            case RoomStatus.Failed:
                room.EndedAt ??= timestamp;
                break;
        }
    }

    private int GetJoinTicketLifetimeSeconds()
    {
        return Math.Max(30, _options.JoinTicketLifetimeSeconds);
    }

    private string NormalizePreferredRegion(string preferredRegion)
    {
        return string.IsNullOrWhiteSpace(preferredRegion)
            ? _options.DefaultPhotonRegion.Trim()
            : preferredRegion.Trim();
    }

    private string NormalizeBackendBaseUrl()
    {
        string baseUrl = _options.PublicBackendBaseUrl.Trim().TrimEnd('/');
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out _))
            throw new InvalidOperationException("GameServer:PublicBackendBaseUrl must be an absolute URL.");

        return baseUrl;
    }

    private static string NormalizeRequired(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException($"{parameterName} is required.", parameterName);

        string normalized = value.Trim();
        if (normalized.Length > MaximumUserIdLength)
            throw new ArgumentException($"{parameterName} must be {MaximumUserIdLength} characters or fewer.", parameterName);

        return normalized;
    }

    private static string NormalizeDisplayName(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            return "Player";

        string normalized = displayName.Trim();
        return normalized.Length <= 31 ? normalized : normalized[..31];
    }

    private static string NormalizeRoomCode(string roomCode)
    {
        if (string.IsNullOrWhiteSpace(roomCode))
            return string.Empty;

        string normalized = roomCode.Trim();
        if (normalized.Length != 6 || normalized.Any(character => character is < '0' or > '9'))
            return string.Empty;

        return normalized;
    }

    private static string NormalizeReason(string reason, string fallback)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return fallback;

        return Truncate(reason.Trim(), 128);
    }

    private static string Truncate(string value, int maximumLength)
    {
        return value.Length <= maximumLength ? value : value[..maximumLength];
    }
}
