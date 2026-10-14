using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SurvivorJourney.Backend.Configuration;
using SurvivorJourney.Backend.Domain.Rooms;
using SurvivorJourney.Backend.Dtos;
using SurvivorJourney.Backend.Models;
using SurvivorJourney.Backend.Repositories;
using SurvivorJourney.Backend.Services;

namespace SurvivorJourney.Backend.Tests;

/// <summary>
/// Wires the real room service, repository, lifecycle, token factory and join-ticket service
/// around a controllable clock and a fake allocator that records what it was asked to do.
/// </summary>
internal sealed class TestRoomHarness
{
    public const string JoinSecret = "unit-test-join-secret";

    public TestRoomHarness(GameServerOptions? options = null)
    {
        Repository = new InMemoryRoomRepository(Clock);
        Options = options ?? new GameServerOptions
        {
            PublicBackendBaseUrl = "http://localhost:5080",
            LocalServerExecutablePath = "server.exe",
            ServerShutdownGraceSeconds = 0
        };
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ROOM_JOIN_TICKET_SECRET"] = JoinSecret
            })
            .Build();
        JoinTickets = new RoomJoinTicketService(
            configuration,
            new TestHostEnvironment(),
            Microsoft.Extensions.Options.Options.Create(Options));
        Service = new RoomService(
            Repository,
            new RoomLifecycle(),
            Allocator,
            new RoomCodeGenerator(),
            TokenFactory,
            JoinTickets,
            new PhotonRegionMapper(Microsoft.Extensions.Options.Options.Create(Options)),
            Clock,
            Microsoft.Extensions.Options.Options.Create(Options),
            NullLogger<RoomService>.Instance);
    }

    public GameServerOptions Options { get; }
    public InMemoryRoomRepository Repository { get; }
    public FakeAllocator Allocator { get; } = new();
    public ManualClock Clock { get; } = new(new DateTimeOffset(2026, 10, 14, 0, 0, 0, TimeSpan.Zero));
    public ServerCallbackTokenFactory TokenFactory { get; } = new();
    public RoomJoinTicketService JoinTickets { get; }
    public RoomService Service { get; }

    public static AuthenticatedPlayer Player(int index) => new() { UserId = index.ToString("x32") };

    public async Task<(Room Room, GameServerSessionMetadata Metadata)> CreateRoomAsync()
    {
        Room room = await Service.CreateAsync(new CreateRoomRequest(), Player(1), CancellationToken.None);
        return (room, Allocator.LastRequest!.Metadata);
    }

    public async Task<Room> CreateReadyRoomAsync()
    {
        (Room room, GameServerSessionMetadata metadata) = await CreateRoomAsync();
        ServerCallbackResult result = await Service.ReportFusionReadyAsync(
            new ServerFusionReadyRequest
            {
                RoomCode = room.RoomCode,
                ServerId = room.ServerId,
                ServerSessionId = room.ServerSessionId,
                PhotonRegion = room.PhotonRegion
            },
            metadata.ServerCallbackCredential,
            CancellationToken.None);
        Assert.Equal(ServerCallbackResult.Accepted, result);
        return (await Service.GetAsync(room.RoomCode, CancellationToken.None))!;
    }

    public string CredentialFor(Room room) => Allocator.Requests
        .Single(request => request.ServerSessionId == room.ServerSessionId)
        .Metadata.ServerCallbackCredential;

    public Task<ServerCallbackResult> ReportPlayersAsync(Room room, params int[] playerIndexes)
    {
        return Service.ReportPlayersAsync(
            new ServerPlayersRequest
            {
                RoomCode = room.RoomCode,
                ServerId = room.ServerId,
                ServerSessionId = room.ServerSessionId,
                UserIds = playerIndexes.Select(index => Player(index).UserId).ToList()
            },
            CredentialFor(room),
            CancellationToken.None);
    }

    public Task<JoinTicketResult> JoinAsync(Room room, int playerIndex)
    {
        return Service.CreateJoinTicketAsync(room.RoomCode, Player(playerIndex), "P" + playerIndex, CancellationToken.None);
    }

    public sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset _now;

        public ManualClock(DateTimeOffset start) => _now = start;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan duration) => _now = _now.Add(duration);
    }

    public sealed class FakeAllocator : IGameServerAllocator
    {
        public List<GameServerAllocationRequest> Requests { get; } = [];
        public List<string> Released { get; } = [];
        public Dictionary<string, bool> Running { get; } = new(StringComparer.Ordinal);
        public Func<GameServerAllocationRequest, Task>? DuringAllocation { get; set; }
        public GameServerAllocationRequest? LastRequest => Requests.LastOrDefault();

        public async Task<GameServerAllocationResult> AllocateAsync(
            GameServerAllocationRequest request,
            CancellationToken cancellationToken)
        {
            Requests.Add(request);
            Running[request.ServerSessionId] = true;
            if (DuringAllocation != null)
                await DuringAllocation(request);

            return new GameServerAllocationResult
            {
                SessionId = request.ServerSessionId,
                Region = request.PreferredPhotonRegion,
                ServerId = request.Metadata.ServerId,
                PublicIpAddress = "127.0.0.1",
                Port = 27015
            };
        }

        public Task ReleaseAsync(string serverSessionId, CancellationToken cancellationToken)
        {
            Released.Add(serverSessionId);
            Running[serverSessionId] = false;
            return Task.CompletedTask;
        }

        public bool? IsAllocationRunning(string serverSessionId)
        {
            return Running.TryGetValue(serverSessionId, out bool running) ? running : null;
        }
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
