using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using SurvivorJourney.Backend.Models;
using SurvivorJourney.Backend.Services;

namespace SurvivorJourney.Backend.Tests;

public sealed class RoomCapacityAndCleanupTests
{
    [Fact]
    public async Task JoinTicket_IsRefused_WhenConnectedPlusReservedPlayersFillTheRoom()
    {
        TestRoomHarness harness = new();
        Room room = await harness.CreateReadyRoomAsync();

        for (int player = 1; player <= room.MaxPlayers; player++)
            Assert.Equal(JoinTicketStatus.Issued, (await harness.JoinAsync(room, player)).Status);

        Assert.Equal(JoinTicketStatus.RoomFull, (await harness.JoinAsync(room, 99)).Status);
        // A player who already holds a seat can always get a fresh ticket (retry / reconnect).
        Assert.Equal(JoinTicketStatus.Issued, (await harness.JoinAsync(room, 2)).Status);
    }

    [Fact]
    public async Task UnusedReservations_Expire_AndFreeTheSeat()
    {
        TestRoomHarness harness = new();
        Room room = await harness.CreateReadyRoomAsync();
        for (int player = 1; player <= room.MaxPlayers; player++)
            await harness.JoinAsync(room, player);
        await harness.ReportPlayersAsync(room, 1, 2, 3);

        harness.Clock.Advance(TimeSpan.FromSeconds(harness.Options.JoinTicketLifetimeSeconds + 1));

        Assert.Equal(JoinTicketStatus.Issued, (await harness.JoinAsync(room, 99)).Status);
    }

    [Fact]
    public async Task PlayerWhoLeft_CanJoinAgain_WhenTheServerReportsTheFreedSeat()
    {
        TestRoomHarness harness = new();
        Room room = await harness.CreateReadyRoomAsync();
        for (int player = 1; player <= room.MaxPlayers; player++)
            await harness.JoinAsync(room, player);
        await harness.ReportPlayersAsync(room, 1, 2, 3, 4);
        Assert.Equal(JoinTicketStatus.RoomFull, (await harness.JoinAsync(room, 5)).Status);

        await harness.ReportPlayersAsync(room, 1, 2, 3);

        Assert.Equal(JoinTicketStatus.Issued, (await harness.JoinAsync(room, 4)).Status);
        Assert.Equal(JoinTicketStatus.RoomFull, (await harness.JoinAsync(room, 5)).Status);
    }

    [Fact]
    public async Task JoinTicket_IsRefused_OnceTheMatchStarted()
    {
        TestRoomHarness harness = new();
        Room room = await harness.CreateReadyRoomAsync();
        await harness.Service.ReportMatchStartedAsync(
            ServerCallbackLifecycleTests.MatchStarted(room),
            harness.CredentialFor(room),
            CancellationToken.None);

        Assert.Equal(JoinTicketStatus.MatchStarted, (await harness.JoinAsync(room, 2)).Status);
    }

    [Fact]
    public async Task Cleanup_FailsRoomsStuckInReadyOrInGame_AndReleasesTheirServers()
    {
        TestRoomHarness harness = new();
        Room ready = await harness.CreateReadyRoomAsync();
        Room inGame = await harness.CreateReadyRoomAsync();
        await harness.Service.ReportMatchStartedAsync(
            ServerCallbackLifecycleTests.MatchStarted(inGame),
            harness.CredentialFor(inGame),
            CancellationToken.None);

        harness.Clock.Advance(TimeSpan.FromSeconds(harness.Options.ReadyRoomTimeoutSeconds + 1));
        await harness.Service.RunCleanupAsync(CancellationToken.None);
        Assert.Equal("ReadyTimedOut", (await harness.Service.GetAsync(ready.RoomCode, CancellationToken.None))!.FailureReason);
        Assert.Equal(RoomStatus.InGame, (await harness.Service.GetAsync(inGame.RoomCode, CancellationToken.None))!.Status);

        harness.Clock.Advance(TimeSpan.FromMinutes(harness.Options.InGameTimeoutMinutes));
        await harness.Service.RunCleanupAsync(CancellationToken.None);
        Room failed = (await harness.Service.GetAsync(inGame.RoomCode, CancellationToken.None))!;
        Assert.Equal(RoomStatus.Failed, failed.Status);
        Assert.Equal("MatchTimedOut", failed.FailureReason);
        Assert.Contains(ready.ServerSessionId, harness.Allocator.Released);
        Assert.Contains(inGame.ServerSessionId, harness.Allocator.Released);
    }

    [Fact]
    public async Task Cleanup_FailsRoom_WhenItsServerProcessExitedWithoutACallback()
    {
        TestRoomHarness harness = new();
        Room room = await harness.CreateReadyRoomAsync();
        harness.Allocator.Running[room.ServerSessionId] = false;

        harness.Clock.Advance(TimeSpan.FromSeconds(harness.Options.ServerProcessExitGraceSeconds + 1));
        await harness.Service.RunCleanupAsync(CancellationToken.None);

        Room failed = (await harness.Service.GetAsync(room.RoomCode, CancellationToken.None))!;
        Assert.Equal(RoomStatus.Failed, failed.Status);
        Assert.Equal("ServerProcessExited", failed.FailureReason);
    }

    [Fact]
    public void JoinTicket_SignedByBackend_VerifiesWithTheRoomKeyGivenToTheServer()
    {
        TestRoomHarness harness = new();
        const string roomCode = "123456";
        const string session = "8a3c2a9e-0000-4000-8000-000000000001";
        string ticket = harness.JoinTickets.Create(
            new RoomJoinTicketClaims
            {
                KeyId = string.Empty,
                RoomCode = roomCode,
                ServerSessionId = session,
                UserId = TestRoomHarness.Player(1).UserId,
                DisplayName = "Tester",
                Nonce = string.Empty
            },
            TimeSpan.FromMinutes(2));
        IReadOnlyList<JoinTicketSigningKey> serverKeys = harness.JoinTickets.GetServerValidationKeys(roomCode, session);

        // Mirrors ServerConnectionTicketValidator in Unity: MAC = HMAC(key, body | 0 | room | 0 | session)[..16].
        byte[] data = FromBase64Url(ticket);
        byte[] body = data[..^16];
        byte[] mac = data[^16..];
        Assert.Equal(0, data[1]);
        Assert.True(MacMatches(serverKeys[data[1]].Secret, body, roomCode, session, mac));
        Assert.False(MacMatches(serverKeys[data[1]].Secret, body, "654321", session, mac));
        Assert.False(MacMatches(TestRoomHarness.JoinSecret, body, roomCode, session, mac));
    }

    [Fact]
    public void RateLimitPartition_IsPerPlayer_NotGlobal()
    {
        DefaultHttpContext first = new();
        first.Request.Headers["X-Player-Id"] = TestRoomHarness.Player(1).UserId;
        DefaultHttpContext second = new();
        second.Request.Headers["X-Player-Id"] = TestRoomHarness.Player(2).UserId;
        DefaultHttpContext malformed = new();
        malformed.Request.Headers["X-Player-Id"] = "not-hex";

        Assert.NotEqual(
            PlayerRateLimitPartition.ResolveCallerKey(first),
            PlayerRateLimitPartition.ResolveCallerKey(second));
        Assert.StartsWith("ip:", PlayerRateLimitPartition.ResolveCallerKey(malformed));
    }

    private static bool MacMatches(string key, byte[] body, string roomCode, string session, byte[] mac)
    {
        byte[] message = [.. body, 0, .. Encoding.UTF8.GetBytes(roomCode), 0, .. Encoding.UTF8.GetBytes(session)];
        byte[] expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), message)[..16];
        return CryptographicOperations.FixedTimeEquals(expected, mac);
    }

    private static byte[] FromBase64Url(string value)
    {
        string base64 = value.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '='));
    }
}
