using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.Options;
using SurvivorJourney.Backend.Configuration;
using SurvivorJourney.Backend.Models;

namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Starts a local dedicated-server executable for room allocation.
/// Prototype limitation: one active room per backend process (single fixed port).
/// Room-scoped secrets are passed through the child's environment block instead of the
/// command line, so they do not show up in process listings.
/// </summary>
public sealed class LocalGameServerAllocator : IGameServerAllocator
{
    public const string CallbackCredentialEnvironmentVariable = "SJ_SERVER_CALLBACK_CREDENTIAL";
    public const string JoinTicketKeysEnvironmentVariable = "SJ_JOIN_TICKET_KEYS";

    private readonly GameServerOptions _options;
    private readonly ConcurrentDictionary<string, DateTimeOffset> _exitedSessions = new(StringComparer.Ordinal);
    private readonly ILogger<LocalGameServerAllocator> _logger;
    private readonly object _processGate = new();
    private Process? _activeProcess;
    private string? _activeServerSessionId;

    public LocalGameServerAllocator(
        IOptions<GameServerOptions> options,
        ILogger<LocalGameServerAllocator> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Value;
        _logger = logger;
    }

    public Task<GameServerAllocationResult> AllocateAsync(
        GameServerAllocationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(_options.LocalServerExecutablePath))
        {
            throw new InvalidOperationException(
                "GameServer:LocalServerExecutablePath must point to the local dedicated-server executable.");
        }

        string executablePath = Path.GetFullPath(_options.LocalServerExecutablePath);
        if (!File.Exists(executablePath))
            throw new FileNotFoundException("The configured local dedicated-server executable was not found.", executablePath);

        if (_options.LocalServerPort is < 1 or > ushort.MaxValue)
            throw new InvalidOperationException("GameServer:LocalServerPort must be between 1 and 65535.");

        ProcessStartInfo startInfo = new(executablePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(executablePath) ?? Environment.CurrentDirectory
        };
        AddDedicatedServerArguments(startInfo.ArgumentList, request, _options.LocalServerPort);
        AddDedicatedServerSecrets(startInfo.Environment, request.Metadata);
        startInfo.ArgumentList.Add("-logFile");
        startInfo.ArgumentList.Add(Path.Combine(startInfo.WorkingDirectory, "server.log"));

        int processId = StartAndTrackLocalServer(
            startInfo,
            request.Metadata.RoomCode,
            request.ServerSessionId);

        _logger.LogInformation(
            "Started local dedicated server process {ProcessId} for room {RoomCode}.",
            processId,
            request.Metadata.RoomCode);

        GameServerAllocationResult result = new()
        {
            SessionId = request.ServerSessionId,
            Region = request.PreferredPhotonRegion,
            ServerId = request.Metadata.ServerId,
            VmId = Environment.MachineName,
            PublicIpAddress = "127.0.0.1",
            Port = _options.LocalServerPort
        };
        return Task.FromResult(result);
    }

    public async Task ReleaseAsync(string serverSessionId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(serverSessionId))
            return;

        Process? processToRelease;
        lock (_processGate)
        {
            if (_activeProcess == null
                || !string.Equals(_activeServerSessionId, serverSessionId, StringComparison.Ordinal))
            {
                return;
            }

            processToRelease = _activeProcess;
            _activeProcess = null;
            _activeServerSessionId = null;
            RememberExitedSession(serverSessionId);
        }

        try
        {
            if (!processToRelease.HasExited)
            {
                _logger.LogInformation(
                    "Stopping local dedicated server process {ProcessId} for session {ServerSessionId}.",
                    processToRelease.Id,
                    serverSessionId);
                processToRelease.Kill(entireProcessTree: true);
                await processToRelease.WaitForExitAsync(cancellationToken);
            }
        }
        catch (InvalidOperationException)
        {
            // The process exited naturally between the liveness check and Kill.
        }
        finally
        {
            processToRelease.Dispose();
        }
    }

    internal static void AddDedicatedServerArguments(
        ICollection<string> arguments,
        GameServerAllocationRequest request,
        int port)
    {
        GameServerSessionMetadata metadata = request.Metadata;
        arguments.Add("-server");
        arguments.Add("-session");
        arguments.Add(metadata.RoomCode);
        arguments.Add("-port");
        arguments.Add(port.ToString());
        arguments.Add("-photonRegion");
        arguments.Add(metadata.PhotonRegion);
        arguments.Add("-backend");
        arguments.Add(metadata.BackendBaseUrl);
        arguments.Add("-serverId");
        arguments.Add(metadata.ServerId);
        arguments.Add("-serverSessionId");
        arguments.Add(metadata.ServerSessionId);
        arguments.Add("-emptyRoomTimeoutSeconds");
        arguments.Add(metadata.EmptyRoomTimeoutSeconds.ToString());
        arguments.Add("-joinTicketLifetimeSeconds");
        arguments.Add(metadata.JoinTicketLifetimeSeconds.ToString());
        arguments.Add("-maxPlayers");
        arguments.Add(metadata.MaxPlayers.ToString());
    }

    /// <summary>
    /// Format of SJ_JOIN_TICKET_KEYS: "keyId:secret;keyId:secret" (index order = ticket key index).
    /// Key ids and base64 secrets never contain ':' or ';'.
    /// </summary>
    internal static void AddDedicatedServerSecrets(
        IDictionary<string, string?> environment,
        GameServerSessionMetadata metadata)
    {
        environment[CallbackCredentialEnvironmentVariable] = metadata.ServerCallbackCredential;
        environment[JoinTicketKeysEnvironmentVariable] = string.Join(
            ";",
            metadata.JoinTicketSigningKeys.Select(key => key.KeyId + ":" + key.Secret));
    }

    public bool? IsAllocationRunning(string serverSessionId)
    {
        if (string.IsNullOrWhiteSpace(serverSessionId))
            return null;

        lock (_processGate)
        {
            if (_activeProcess != null
                && string.Equals(_activeServerSessionId, serverSessionId, StringComparison.Ordinal))
            {
                return !_activeProcess.HasExited;
            }
        }

        return _exitedSessions.ContainsKey(serverSessionId) ? false : null;
    }

    private int StartAndTrackLocalServer(
        ProcessStartInfo startInfo,
        string roomCode,
        string serverSessionId)
    {
        lock (_processGate)
        {
            if (_activeProcess != null)
            {
                if (!_activeProcess.HasExited)
                {
                    throw new InvalidOperationException(
                        "Local hosting supports one active dedicated-server room at a time.");
                }

                _activeProcess.Dispose();
                _activeProcess = null;
            }

            Process? process = Process.Start(startInfo);
            if (process == null)
                throw new InvalidOperationException("The local dedicated-server process could not be started.");

            int processId = process.Id;
            process.EnableRaisingEvents = true;
            process.Exited += HandleLocalServerExited;
            _activeProcess = process;
            _activeServerSessionId = serverSessionId;
            _logger.LogInformation(
                "Reserved the local dedicated-server slot for room {RoomCode} (process {ProcessId}).",
                roomCode,
                processId);
            return processId;
        }
    }

    private void RememberExitedSession(string? serverSessionId)
    {
        if (string.IsNullOrWhiteSpace(serverSessionId))
            return;

        DateTimeOffset now = DateTimeOffset.UtcNow;
        _exitedSessions[serverSessionId] = now;
        foreach (KeyValuePair<string, DateTimeOffset> entry in _exitedSessions)
        {
            if (now - entry.Value > TimeSpan.FromHours(1))
                _exitedSessions.TryRemove(entry.Key, out _);
        }
    }

    private void HandleLocalServerExited(object? sender, EventArgs arguments)
    {
        if (sender is not Process exitedProcess)
            return;

        int processId = exitedProcess.Id;
        lock (_processGate)
        {
            if (!ReferenceEquals(_activeProcess, exitedProcess))
                return;

            RememberExitedSession(_activeServerSessionId);
            _activeProcess = null;
            _activeServerSessionId = null;
        }

        exitedProcess.Dispose();
        _logger.LogInformation("Local dedicated server process {ProcessId} exited.", processId);
    }
}
