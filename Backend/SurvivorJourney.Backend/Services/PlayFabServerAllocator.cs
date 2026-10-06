using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using SurvivorJourney.Backend.Configuration;
using SurvivorJourney.Backend.Models;

namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Allocates a PlayFab MPS server with a title entity token kept exclusively in the backend process.
/// </summary>
public sealed class PlayFabServerAllocator : IPlayFabServerAllocator
{
    private const string ClientName = "playfab-mps";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly PlayFabOptions _options;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private CachedTitleToken? _cachedToken;

    public PlayFabServerAllocator(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        IOptions<PlayFabOptions> options)
    {
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(options);
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _options = options.Value;
    }

    public async Task<GameServerAllocationResult> AllocateAsync(
        GameServerAllocationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureConfiguration();

        string entityToken = await GetTitleEntityTokenAsync(cancellationToken);
        HttpClient client = _httpClientFactory.CreateClient(ClientName);
        Uri endpoint = CreateEndpoint("MultiplayerServer/RequestMultiplayerServer");
        PlayFabAllocationPayload payload = new()
        {
            BuildId = _options.BuildId,
            SessionId = request.PlayFabSessionId,
            PreferredRegions = [request.PreferredPlayFabRegion],
            SessionCookie = request.SessionCookie,
            InitialPlayers = request.InitialPlayers.ToArray()
        };

        using HttpRequestMessage httpRequest = new(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(payload, options: _jsonOptions)
        };
        httpRequest.Headers.Add("X-EntityToken", entityToken);

        using HttpResponseMessage response = await client.SendAsync(httpRequest, cancellationToken);
        JsonDocument document = await ReadResponseAsync(response, cancellationToken);
        using (document)
        {
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException($"PlayFab MPS allocation failed with HTTP {(int)response.StatusCode}.");

            PlayFabAllocationResponse? allocation = DeserializePayload<PlayFabAllocationResponse>(document);
            if (allocation == null
                || string.IsNullOrWhiteSpace(allocation.SessionId)
                || string.IsNullOrWhiteSpace(allocation.Region))
            {
                throw new InvalidOperationException("PlayFab MPS returned an incomplete allocation response.");
            }

            int? port = allocation.Ports?
                .FirstOrDefault(candidate => string.Equals(candidate.Protocol, "UDP", StringComparison.OrdinalIgnoreCase))?
                .Num;
            port ??= allocation.Ports?.FirstOrDefault()?.Num;

            return new GameServerAllocationResult
            {
                SessionId = allocation.SessionId,
                Region = allocation.Region,
                ServerId = allocation.ServerId,
                VmId = allocation.VmId,
                PublicIpAddress = allocation.Ipv4Address,
                Port = port
            };
        }
    }

    private async Task<string> GetTitleEntityTokenAsync(CancellationToken cancellationToken)
    {
        CachedTitleToken? existing = _cachedToken;
        if (existing != null && existing.ExpiresAt > DateTimeOffset.UtcNow.AddMinutes(5))
            return existing.Value;

        await _tokenLock.WaitAsync(cancellationToken);
        try
        {
            existing = _cachedToken;
            if (existing != null && existing.ExpiresAt > DateTimeOffset.UtcNow.AddMinutes(5))
                return existing.Value;

            string secret = _configuration["PLAYFAB_SECRET_KEY"] ?? string.Empty;
            if (string.IsNullOrWhiteSpace(secret))
                throw new InvalidOperationException("PLAYFAB_SECRET_KEY is not configured for the backend process.");

            HttpClient client = _httpClientFactory.CreateClient(ClientName);
            using HttpRequestMessage request = new(HttpMethod.Post, CreateEndpoint("Authentication/GetEntityToken"))
            {
                Content = JsonContent.Create(new { }, options: _jsonOptions)
            };
            request.Headers.Add("X-SecretKey", secret);

            using HttpResponseMessage response = await client.SendAsync(request, cancellationToken);
            JsonDocument document = await ReadResponseAsync(response, cancellationToken);
            using (document)
            {
                if (!response.IsSuccessStatusCode)
                    throw new InvalidOperationException($"PlayFab title token request failed with HTTP {(int)response.StatusCode}.");

                PlayFabEntityTokenResponse? token = DeserializePayload<PlayFabEntityTokenResponse>(document);
                if (token == null || string.IsNullOrWhiteSpace(token.EntityToken))
                    throw new InvalidOperationException("PlayFab did not return a title entity token.");

                DateTimeOffset expiresAt = token.TokenExpiration ?? DateTimeOffset.UtcNow.AddMinutes(30);
                _cachedToken = new CachedTitleToken(token.EntityToken, expiresAt);
                return token.EntityToken;
            }
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private void EnsureConfiguration()
    {
        if (string.IsNullOrWhiteSpace(_options.TitleId) || string.IsNullOrWhiteSpace(_options.BuildId))
        {
            throw new InvalidOperationException(
                "PlayFab:TitleId and PlayFab:BuildId must be configured before PlayFab allocation is enabled.");
        }
    }

    private Uri CreateEndpoint(string path)
    {
        return new Uri($"https://{_options.TitleId}.playfabapi.com/{path}", UriKind.Absolute);
    }

    private static async Task<JsonDocument> ReadResponseAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        await using Stream content = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonDocument.ParseAsync(content, cancellationToken: cancellationToken);
    }

    private T? DeserializePayload<T>(JsonDocument document)
    {
        JsonElement root = document.RootElement;
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("data", out JsonElement data))
            root = data;

        return JsonSerializer.Deserialize<T>(root.GetRawText(), _jsonOptions);
    }

    private sealed record CachedTitleToken(string Value, DateTimeOffset ExpiresAt);

    private sealed class PlayFabEntityTokenResponse
    {
        public string? EntityToken { get; init; }
        public DateTimeOffset? TokenExpiration { get; init; }
    }

    private sealed class PlayFabAllocationPayload
    {
        public required string BuildId { get; init; }
        public required string SessionId { get; init; }
        public required string[] PreferredRegions { get; init; }
        public required string SessionCookie { get; init; }
        public required string[] InitialPlayers { get; init; }
    }

    private sealed class PlayFabAllocationResponse
    {
        public string? SessionId { get; init; }
        public string? Region { get; init; }
        public string? ServerId { get; init; }
        public string? VmId { get; init; }
        public string? Ipv4Address { get; init; }
        public PlayFabPort[]? Ports { get; init; }
    }

    private sealed class PlayFabPort
    {
        public int Num { get; init; }
        public string? Protocol { get; init; }
    }
}
