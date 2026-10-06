using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using SurvivorJourney.Backend.Configuration;
using SurvivorJourney.Backend.Models;

namespace SurvivorJourney.Backend.Services;

/// <summary>
/// Resolves a PlayFab client session ticket to the PlayFab user ID on the backend.
/// </summary>
public sealed class PlayFabSessionTicketAuthenticator : IPlayerAuthenticator
{
    private const string ClientName = "playfab-player-auth";
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromSeconds(60);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly PlayFabOptions _options;
    private readonly IMemoryCache _cache;
    private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public PlayFabSessionTicketAuthenticator(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        IOptions<PlayFabOptions> options,
        IMemoryCache cache)
    {
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(cache);
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _options = options.Value;
        _cache = cache;
    }

    public async Task<PlayerAuthenticationResult> AuthenticateAsync(
        string? credential,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(credential))
            return PlayerAuthenticationResult.Failed(PlayerAuthenticationStatus.MissingCredential);

        string sessionTicket = credential.Trim();
        if (_cache.TryGetValue(GetCacheKey(sessionTicket), out AuthenticatedPlayer? cachedPlayer)
            && cachedPlayer != null)
        {
            return PlayerAuthenticationResult.Authenticated(cachedPlayer);
        }

        if (string.IsNullOrWhiteSpace(_options.TitleId)
            || string.IsNullOrWhiteSpace(_configuration["PLAYFAB_SECRET_KEY"]))
        {
            return PlayerAuthenticationResult.Failed(PlayerAuthenticationStatus.ProviderUnavailable);
        }

        HttpClient client = _httpClientFactory.CreateClient(ClientName);
        using HttpRequestMessage request = new(
            HttpMethod.Post,
            $"https://{_options.TitleId}.playfabapi.com/Server/AuthenticateSessionTicket")
        {
            Content = JsonContent.Create(new AuthenticateSessionTicketRequest
            {
                SessionTicket = sessionTicket
            }, options: _jsonOptions)
        };
        request.Headers.Add("X-SecretKey", _configuration["PLAYFAB_SECRET_KEY"]);

        try
        {
            using HttpResponseMessage response = await client.SendAsync(request, cancellationToken);
            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return PlayerAuthenticationResult.Failed(PlayerAuthenticationStatus.InvalidCredential);

            if (!response.IsSuccessStatusCode)
                return PlayerAuthenticationResult.Failed(PlayerAuthenticationStatus.ProviderUnavailable);

            PlayFabEnvelope<AuthenticateSessionTicketResponse>? envelope = await response.Content
                .ReadFromJsonAsync<PlayFabEnvelope<AuthenticateSessionTicketResponse>>(_jsonOptions, cancellationToken);
            string? userId = envelope?.Data?.UserInfo?.PlayFabId;
            if (envelope?.Data?.IsSessionTicketExpired != false || string.IsNullOrWhiteSpace(userId))
                return PlayerAuthenticationResult.Failed(PlayerAuthenticationStatus.InvalidCredential);

            AuthenticatedPlayer player = new() { UserId = userId.Trim() };
            _cache.Set(GetCacheKey(sessionTicket), player, CacheLifetime);
            return PlayerAuthenticationResult.Authenticated(player);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (HttpRequestException)
        {
            return PlayerAuthenticationResult.Failed(PlayerAuthenticationStatus.ProviderUnavailable);
        }
        catch (JsonException)
        {
            return PlayerAuthenticationResult.Failed(PlayerAuthenticationStatus.ProviderUnavailable);
        }
    }

    private static string GetCacheKey(string sessionTicket)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(sessionTicket));
        return "playfab-session:" + Convert.ToHexString(hash);
    }

    private sealed class AuthenticateSessionTicketRequest
    {
        [JsonPropertyName("SessionTicket")]
        public required string SessionTicket { get; init; }
    }

    private sealed class PlayFabEnvelope<T>
    {
        public T? Data { get; init; }
    }

    private sealed class AuthenticateSessionTicketResponse
    {
        public bool IsSessionTicketExpired { get; init; }
        public PlayFabUserInfo? UserInfo { get; init; }
    }

    private sealed class PlayFabUserInfo
    {
        public string? PlayFabId { get; init; }
    }
}
