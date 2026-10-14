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

    private readonly IRoomRepository _repository;
    private readonly IRoomLifecycle _roomLifecycle;
    private readonly IGameServerAllocator _allocator;
    private readonly IRoomCodeGenerator _roomCodeGenerator;
    private readonly IServerTicketService _serverTicketService;
    private readonly IRoomJoinTicketService _joinTicketService;
    private readonly IPhotonRegionMapper _regionMapper;
    private readonly GameServerOptions _options;
    private readonly ILogger<RoomService> _logger;
    private readonly JsonSerializerOptions _sessionCookieJsonOptions = new(JsonSerializerDefaults.Web);

    public RoomService(
        IRoomRepository repository,
        IRoomLifecycle roomLifecycle,
        IGameServerAllocator allocator,
        IRoomCodeGenerator roomCodeGenerator,
        IServerTicketService serverTicketService,
        IRoomJoinTicketService joinTicketService,
        IPhotonRegionMapper regionMapper,
        IOptions<GameServerOptions> options,
        ILogger<RoomService> logger)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(roomLifecycle);
        ArgumentNullException.ThrowIfNull(allocator);
        ArgumentNullException.ThrowIfNull(roomCodeGenerator);
        ArgumentNullException.ThrowIfNull(serverTicketService);
        ArgumentNullException.ThrowIfNull(joinTicketService);
        ArgumentNullException.ThrowIfNull(regionMapper);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);
        _repository = repository;
        _roomLifecycle = roomLifecycle;
        _allocator = allocator;
        _roomCodeGenerator = roomCodeGenerator;
        _serverTicketService = serverTicketService;
        _joinTicketService = joinTicketService;
        _regionMapper = regionMapper;
        _options = options.Value;
        _logger = logger;
    }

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

        Room room = await CreatePendingRoomAsync(
            creatorUserId,
            photonRegion,
            cancellationToken);
        _logger.LogInformation("[ROOM] Created {RoomCode} for player {PlayerId}.", room.RoomCode, creatorUserId);

        try
        {
            long issuedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            string serverTicket = _serverTicketService.Create(new ServerTicketClaims
            {
                ServerId = room.ServerId,
                RoomCode = room.RoomCode,
                ServerSessionId = room.ServerSessionId,
                IssuedAtUnixSeconds = issuedAt,
                ExpiresAtUnixSeconds = issuedAt + Math.Max(30, _options.ServerTicketLifetimeSeconds)
            });
            GameServerSessionMetadata metadata = new()
            {
                RoomCode = room.RoomCode,
                PhotonRegion = room.PhotonRegion,
                ServerId = room.ServerId,
                ServerSessionId = room.ServerSessionId,
                BackendBaseUrl = NormalizeBackendBaseUrl(),
                ServerTicket = serverTicket,
                ServerTicketSecret = _serverTicketService.ValidationSecret,
                JoinTicketSigningKeys = _joinTicketService.GetServerValidationKeys(),
                MaxPlayers = room.MaxPlayers,
                EmptyRoomTimeoutSeconds = _options.EmptyRoomTimeoutSeconds,
                JoinTicketLifetimeSeconds = _options.JoinTicketLifetimeSeconds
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
                    // An allocated process can report FusionStarting/Ready before
                    // RequestMultiplayerServer returns. Preserve that trusted state.
                    if (_roomLifecycle.CanTransition(storedRoom.Status, RoomStatus.ServerStarting))
                        storedRoom.Status = RoomStatus.ServerStarting;

                    storedRoom.WorkerId = allocation.VmId;
                    storedRoom.ServerPublicIp = allocation.PublicIpAddress;
                    storedRoom.ServerPort = allocation.Port;
                    storedRoom.FailureReason = null;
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

    public string CreateJoinTicket(Room room, AuthenticatedPlayer player, string requestedDisplayName)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(player);
        if (room.Status != RoomStatus.Ready)
            throw new InvalidOperationException("A room admission ticket can only be issued while the room is ready.");

        RoomJoinTicketClaims claims = new()
        {
            KeyId = string.Empty,
            RoomCode = room.RoomCode,
            ServerSessionId = room.ServerSessionId,
            UserId = NormalizeRequired(player.UserId, "userId"),
            DisplayName = NormalizeDisplayName(requestedDisplayName),
            Nonce = string.Empty
        };
        return _joinTicketService.Create(claims, TimeSpan.FromSeconds(Math.Max(30, _options.JoinTicketLifetimeSeconds)));
    }

    public Task<ServerCallbackResult> ReportFusionStartingAsync(
        ServerFusionStartingRequest request,
        string serverToken,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return TransitionFromServerAsync(
            request.RoomCode,
            request.ServerId,
            request.ServerSessionId,
            serverToken,
            RoomStatus.FusionStarting,
            null,
            cancellationToken);
    }

    public Task<ServerCallbackResult> ReportFusionReadyAsync(
        ServerFusionReadyRequest request,
        string serverToken,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return TransitionFromServerAsync(
            request.RoomCode,
            request.ServerId,
            request.ServerSessionId,
            serverToken,
            RoomStatus.Ready,
            string.IsNullOrWhiteSpace(request.PhotonRegion) ? null : request.PhotonRegion.Trim(),
            cancellationToken);
    }

    public Task<ServerCallbackResult> ReportMatchStartedAsync(
        ServerMatchStartedRequest request,
        string serverToken,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return TransitionFromServerAsync(
            request.RoomCode,
            request.ServerId,
            request.ServerSessionId,
            serverToken,
            RoomStatus.InGame,
            null,
            cancellationToken);
    }

    public Task<ServerCallbackResult> ReportEndedAsync(
        ServerEndedRequest request,
        string serverToken,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return TransitionFromServerAsync(
            request.RoomCode,
            request.ServerId,
            request.ServerSessionId,
            serverToken,
            RoomStatus.Ended,
            null,
            cancellationToken,
            NormalizeReason(request.Reason, "GameFinished"));
    }

    public Task<ServerCallbackResult> ReportFailedAsync(
        ServerFailedRequest request,
        string serverToken,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return TransitionFromServerAsync(
            request.RoomCode,
            request.ServerId,
            request.ServerSessionId,
            serverToken,
            RoomStatus.Failed,
            null,
            cancellationToken,
            NormalizeReason(request.Reason, "ServerFailed"));
    }

    public async Task RunCleanupAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        IReadOnlyCollection<Room> rooms = await _repository.GetAllAsync(cancellationToken);
        foreach (Room room in rooms)
        {
            cancellationToken.ThrowIfCancellationRequested();
            TimeSpan age = now - room.UpdatedAt;
            if (room.Status == RoomStatus.Allocating
                && age > TimeSpan.FromSeconds(_options.AllocationTimeoutSeconds))
            {
                await MarkRoomFailedAsync(room.RoomCode, "AllocationTimedOut", cancellationToken);
                continue;
            }

            if ((room.Status == RoomStatus.ServerStarting || room.Status == RoomStatus.FusionStarting)
                && age > TimeSpan.FromSeconds(_options.FusionStartupTimeoutSeconds))
            {
                await MarkRoomFailedAsync(room.RoomCode, "FusionStartupTimedOut", cancellationToken);
                continue;
            }

            if ((room.Status == RoomStatus.Ended || room.Status == RoomStatus.Failed)
                && age > TimeSpan.FromMinutes(_options.EndedRoomRetentionMinutes))
            {
                await _repository.RemoveAsync(room.RoomCode, cancellationToken);
                _logger.LogInformation("Removed expired room {RoomCode} from transient storage.", room.RoomCode);
            }
        }
    }

    private async Task<Room> CreatePendingRoomAsync(
        string creatorUserId,
        string photonRegion,
        CancellationToken cancellationToken)
    {
        for (int attempt = 0; attempt < MaximumRoomCodeAttempts; attempt++)
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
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
                CreatedAt = now,
                UpdatedAt = now
            };

            if (await _repository.TryAddAsync(room, cancellationToken))
                return room;
        }

        throw new InvalidOperationException("Could not reserve a unique room code.");
    }

    private async Task<ServerCallbackResult> TransitionFromServerAsync(
        string roomCode,
        string serverId,
        string serverSessionId,
        string serverTicket,
        RoomStatus nextStatus,
        string? reportedPhotonRegion,
        CancellationToken cancellationToken,
        string? reason = null)
    {
        roomCode = NormalizeRoomCode(roomCode);
        Room? room = await _repository.GetAsync(roomCode, cancellationToken);
        if (room == null)
            return ServerCallbackResult.NotFound;

        if (!string.Equals(room.ServerId, serverId, StringComparison.Ordinal)
            || !_serverTicketService.IsValid(serverTicket, serverId, roomCode, serverSessionId))
        {
            return ServerCallbackResult.Unauthorized;
        }

        if (reportedPhotonRegion != null
            && !string.Equals(room.PhotonRegion, reportedPhotonRegion, StringComparison.OrdinalIgnoreCase))
        {
            return ServerCallbackResult.InvalidState;
        }

        ServerCallbackResult result = ServerCallbackResult.InvalidState;
        Room? updatedRoom = await _repository.UpdateAsync(
            roomCode,
            storedRoom =>
            {
                if (storedRoom.Status == nextStatus)
                {
                    result = ServerCallbackResult.Accepted;
                    return;
                }

                if (!_roomLifecycle.CanTransition(storedRoom.Status, nextStatus))
                    return;

                storedRoom.Status = nextStatus;
                storedRoom.FailureReason = reason;
                SetLifecycleTimestamp(storedRoom, nextStatus, DateTimeOffset.UtcNow);
                result = ServerCallbackResult.Accepted;
            },
            cancellationToken);

        if (updatedRoom == null)
            return ServerCallbackResult.NotFound;

        if (result == ServerCallbackResult.Accepted
            && nextStatus is RoomStatus.Ended or RoomStatus.Failed)
        {
            await ReleaseAllocationAsync(room.ServerSessionId, CancellationToken.None);
        }

        return result;
    }

    private async Task MarkRoomFailedAsync(string roomCode, string reason, CancellationToken cancellationToken)
    {
        Room? updatedRoom = await _repository.UpdateAsync(
            roomCode,
            room =>
            {
                if (!_roomLifecycle.CanTransition(room.Status, RoomStatus.Failed))
                    return;

                room.Status = RoomStatus.Failed;
                room.FailureReason = reason;
            },
            cancellationToken);

        if (updatedRoom?.Status == RoomStatus.Failed)
            await ReleaseAllocationAsync(updatedRoom.ServerSessionId, CancellationToken.None);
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
                room.EndedAt ??= timestamp;
                break;
            case RoomStatus.Failed:
                room.EndedAt ??= timestamp;
                break;
        }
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
        if (normalized.Length > 64)
            throw new ArgumentException($"{parameterName} must be 64 characters or fewer.", parameterName);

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

        string normalized = reason.Trim();
        return normalized.Length <= 128 ? normalized : normalized[..128];
    }
}
