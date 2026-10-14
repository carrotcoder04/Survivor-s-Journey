using SurvivorJourney.Backend.Dtos;
using SurvivorJourney.Backend.Models;
using SurvivorJourney.Backend.Services;

namespace SurvivorJourney.Backend.Tests;

public sealed class ServerCallbackLifecycleTests
{
    [Fact]
    public async Task LifecycleCallbacks_AreAccepted_LongAfterTheOld180SecondTicketWouldHaveExpired()
    {
        TestRoomHarness harness = new();
        Room room = await harness.CreateReadyRoomAsync();
        string credential = harness.CredentialFor(room);

        harness.Clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Equal(ServerCallbackResult.Accepted, await harness.Service.ReportMatchStartedAsync(
            MatchStarted(room), credential, CancellationToken.None));

        harness.Clock.Advance(TimeSpan.FromMinutes(60));
        Assert.Equal(ServerCallbackResult.Accepted, await harness.Service.ReportEndedAsync(
            Ended(room, "GameFinished"), credential, CancellationToken.None));

        Room ended = (await harness.Service.GetAsync(room.RoomCode, CancellationToken.None))!;
        Assert.Equal(RoomStatus.Ended, ended.Status);
        Assert.Contains(room.ServerSessionId, harness.Allocator.Released);
    }

    [Fact]
    public async Task Callback_IsRejected_AfterTheRoomScopedCredentialExpires()
    {
        TestRoomHarness harness = new();
        Room room = await harness.CreateReadyRoomAsync();

        harness.Clock.Advance(TimeSpan.FromMinutes(harness.Options.ServerCallbackCredentialLifetimeMinutes + 1));

        Assert.Equal(ServerCallbackResult.Unauthorized, await harness.Service.ReportMatchStartedAsync(
            MatchStarted(room), harness.CredentialFor(room), CancellationToken.None));
    }

    [Fact]
    public async Task Callback_IsRejected_WithAnotherRoomsCredentialOrWrongIdentity()
    {
        TestRoomHarness harness = new();
        Room first = await harness.CreateReadyRoomAsync();
        Room second = await harness.CreateReadyRoomAsync();

        Assert.Equal(ServerCallbackResult.Unauthorized, await harness.Service.ReportMatchStartedAsync(
            MatchStarted(first), harness.CredentialFor(second), CancellationToken.None));
        Assert.Equal(ServerCallbackResult.Unauthorized, await harness.Service.ReportMatchStartedAsync(
            new ServerMatchStartedRequest
            {
                RoomCode = first.RoomCode,
                ServerId = second.ServerId,
                ServerSessionId = first.ServerSessionId
            },
            harness.CredentialFor(first),
            CancellationToken.None));
        Assert.Equal(ServerCallbackResult.Unauthorized, await harness.Service.ReportMatchStartedAsync(
            MatchStarted(first), "not-a-credential", CancellationToken.None));
    }

    [Fact]
    public async Task RepeatedEndedCallback_IsIdempotent_AndKeepsTheFirstResult()
    {
        TestRoomHarness harness = new();
        Room room = await harness.CreateReadyRoomAsync();
        string credential = harness.CredentialFor(room);
        await harness.ReportPlayersAsync(room, 1, 2);
        await harness.Service.ReportMatchStartedAsync(MatchStarted(room), credential, CancellationToken.None);

        ServerEndedRequest victory = Ended(room, "GameFinished", new ServerMatchResultDto
        {
            Outcome = "Victory",
            WavesCleared = 20,
            TeamLevel = 9,
            Rewards =
            [
                new ServerPlayerRewardDto { UserId = TestRoomHarness.Player(1).UserId, Gold = 50 },
                new ServerPlayerRewardDto { UserId = TestRoomHarness.Player(7).UserId, Gold = 999 }
            ]
        });
        ServerEndedRequest defeat = Ended(room, "Retry", new ServerMatchResultDto { Outcome = "Defeat" });

        Assert.Equal(ServerCallbackResult.Accepted, await harness.Service.ReportEndedAsync(victory, credential, CancellationToken.None));
        Assert.Equal(ServerCallbackResult.Accepted, await harness.Service.ReportEndedAsync(victory, credential, CancellationToken.None));
        Assert.Equal(ServerCallbackResult.Accepted, await harness.Service.ReportEndedAsync(defeat, credential, CancellationToken.None));

        Room ended = (await harness.Service.GetAsync(room.RoomCode, CancellationToken.None))!;
        Assert.Equal("Victory", ended.MatchResult!.Outcome);
        Assert.Equal("GameFinished", ended.FailureReason);
        // Player 7 never joined the room, so the server cannot credit them.
        PlayerMatchReward reward = Assert.Single(ended.MatchResult.Rewards);
        Assert.Equal(TestRoomHarness.Player(1).UserId, reward.UserId);
        Assert.Single(harness.Allocator.Released);
    }

    [Fact]
    public async Task Callbacks_ThatArriveBeforeAllocationReturns_ArePreserved()
    {
        TestRoomHarness harness = new();
        harness.Allocator.DuringAllocation = async request =>
        {
            Room pending = (await harness.Service.GetAsync(request.Metadata.RoomCode, CancellationToken.None))!;
            await harness.Service.ReportFusionReadyAsync(
                new ServerFusionReadyRequest
                {
                    RoomCode = pending.RoomCode,
                    ServerId = pending.ServerId,
                    ServerSessionId = pending.ServerSessionId,
                    PhotonRegion = pending.PhotonRegion
                },
                request.Metadata.ServerCallbackCredential,
                CancellationToken.None);
        };

        Room room = await harness.Service.CreateAsync(new CreateRoomRequest(), TestRoomHarness.Player(1), CancellationToken.None);

        Assert.Equal(RoomStatus.Ready, room.Status);
        Assert.Equal("127.0.0.1", room.ServerPublicIp);
    }

    [Fact]
    public async Task EarlyFailureCallback_KeepsItsReason_AfterAllocationReturns()
    {
        TestRoomHarness harness = new();
        harness.Allocator.DuringAllocation = async request =>
        {
            Room pending = (await harness.Service.GetAsync(request.Metadata.RoomCode, CancellationToken.None))!;
            await harness.Service.ReportFailedAsync(
                new ServerFailedRequest
                {
                    RoomCode = pending.RoomCode,
                    ServerId = pending.ServerId,
                    ServerSessionId = pending.ServerSessionId,
                    Reason = "FusionStartFailed"
                },
                request.Metadata.ServerCallbackCredential,
                CancellationToken.None);
        };

        Room room = await harness.Service.CreateAsync(new CreateRoomRequest(), TestRoomHarness.Player(1), CancellationToken.None);

        Assert.Equal(RoomStatus.Failed, room.Status);
        Assert.Equal("FusionStartFailed", room.FailureReason);
    }

    [Fact]
    public async Task ServerMetadata_ContainsOnlyRoomScopedSecrets_AndKeepsThemOffTheCommandLine()
    {
        TestRoomHarness harness = new();
        (Room first, GameServerSessionMetadata firstMetadata) = await harness.CreateRoomAsync();
        (_, GameServerSessionMetadata secondMetadata) = await harness.CreateRoomAsync();

        Assert.NotEqual(TestRoomHarness.JoinSecret, firstMetadata.JoinTicketSigningKeys[0].Secret);
        Assert.NotEqual(firstMetadata.JoinTicketSigningKeys[0].Secret, secondMetadata.JoinTicketSigningKeys[0].Secret);
        Assert.NotEqual(firstMetadata.ServerCallbackCredential, secondMetadata.ServerCallbackCredential);

        List<string> arguments = [];
        LocalGameServerAllocator.AddDedicatedServerArguments(arguments, harness.Allocator.Requests[0], 27015);
        Assert.DoesNotContain(firstMetadata.ServerCallbackCredential, arguments);
        Assert.DoesNotContain(arguments, argument => argument.Contains(firstMetadata.JoinTicketSigningKeys[0].Secret));

        Dictionary<string, string?> environment = [];
        LocalGameServerAllocator.AddDedicatedServerSecrets(environment, firstMetadata);
        Assert.Equal(firstMetadata.ServerCallbackCredential, environment[LocalGameServerAllocator.CallbackCredentialEnvironmentVariable]);
        Assert.Equal(first.RoomCode, arguments[arguments.IndexOf("-session") + 1]);
    }

    internal static ServerMatchStartedRequest MatchStarted(Room room) => new()
    {
        RoomCode = room.RoomCode,
        ServerId = room.ServerId,
        ServerSessionId = room.ServerSessionId
    };

    internal static ServerEndedRequest Ended(Room room, string reason, ServerMatchResultDto? result = null) => new()
    {
        RoomCode = room.RoomCode,
        ServerId = room.ServerId,
        ServerSessionId = room.ServerSessionId,
        Reason = reason,
        Result = result
    };
}
