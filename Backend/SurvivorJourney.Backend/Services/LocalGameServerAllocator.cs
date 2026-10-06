using System.Diagnostics;
using Microsoft.Extensions.Options;
using SurvivorJourney.Backend.Configuration;
using SurvivorJourney.Backend.Models;

namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Starts a local dedicated-server executable so the production room flow can be tested without PlayFab.
/// </summary>
public sealed class LocalGameServerAllocator : IGameServerAllocator
{
    private readonly GameServerOptions _options;
    private readonly ILogger<LocalGameServerAllocator> _logger;
    private readonly object _processGate = new();
    private Process? _activeProcess;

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

        int processId = StartAndTrackLocalServer(startInfo, request.Metadata.RoomCode);

        _logger.LogInformation(
            "Started local dedicated server process {ProcessId} for room {RoomCode}.",
            processId,
            request.Metadata.RoomCode);

        GameServerAllocationResult result = new()
        {
            SessionId = request.PlayFabSessionId,
            Region = request.PreferredPlayFabRegion,
            ServerId = $"local-{processId}",
            VmId = Environment.MachineName,
            PublicIpAddress = "127.0.0.1",
            Port = _options.LocalServerPort
        };
        return Task.FromResult(result);
    }

    private static void AddDedicatedServerArguments(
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
        arguments.Add("-callbackToken");
        arguments.Add(metadata.CallbackToken);
        foreach (JoinTicketSigningKey key in metadata.JoinTicketSigningKeys)
        {
            arguments.Add("-joinTicketKeyId");
            arguments.Add(key.KeyId);
            arguments.Add("-joinTicketSecret");
            arguments.Add(key.Secret);
        }
        arguments.Add("-playFabSessionId");
        arguments.Add(metadata.PlayFabSessionId);
        arguments.Add("-emptyRoomTimeoutSeconds");
        arguments.Add(metadata.EmptyRoomTimeoutSeconds.ToString());
        arguments.Add("-joinTicketLifetimeSeconds");
        arguments.Add(metadata.JoinTicketLifetimeSeconds.ToString());
    }

    private int StartAndTrackLocalServer(ProcessStartInfo startInfo, string roomCode)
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
            _logger.LogInformation(
                "Reserved the local dedicated-server slot for room {RoomCode} (process {ProcessId}).",
                roomCode,
                processId);
            return processId;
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

            _activeProcess = null;
        }

        exitedProcess.Dispose();
        _logger.LogInformation("Local dedicated server process {ProcessId} exited.", processId);
    }
}
