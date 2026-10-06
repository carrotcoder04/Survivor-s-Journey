using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using MySql.Data.MySqlClient;
using SurvivorJourney.Backend.Configuration;
using SurvivorJourney.Backend.Domain.Rooms;
using SurvivorJourney.Backend.Infrastructure.Persistence;
using SurvivorJourney.Backend.Models;
using SurvivorJourney.Backend.Repositories;
using SurvivorJourney.Backend.Services;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

bool trustForwardedHeaders = builder.Configuration.GetValue<bool>("ReverseProxy:TrustForwardedHeaders");
if (trustForwardedHeaders)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    });
}

builder.Services.Configure<PlayFabOptions>(
    builder.Configuration.GetSection(PlayFabOptions.SectionName));
builder.Services.Configure<GameServerOptions>(
    builder.Configuration.GetSection(GameServerOptions.SectionName));
builder.Services.AddControllers().AddJsonOptions(options =>
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddHttpClient("playfab-mps", client => client.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddHttpClient("playfab-player-auth", client => client.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddMemoryCache();
builder.Services.AddRateLimiter(options =>
{
    options.AddFixedWindowLimiter("room-create", limiterOptions =>
    {
        limiterOptions.PermitLimit = 10;
        limiterOptions.Window = TimeSpan.FromMinutes(1);
        limiterOptions.QueueLimit = 0;
    });
    options.AddPolicy("room-status", context =>
    {
        string partitionKey = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 60,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });
    options.AddFixedWindowLimiter("room-join", limiterOptions =>
    {
        limiterOptions.PermitLimit = 30;
        limiterOptions.Window = TimeSpan.FromMinutes(1);
        limiterOptions.QueueLimit = 0;
    });
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
});

string connectionString = builder.Configuration.GetConnectionString("Rooms") ?? string.Empty;
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("ConnectionStrings:Rooms must be configured for MySQL room persistence.");

connectionString = new MySqlConnectionStringBuilder(connectionString)
{
    Pooling = true
}.ConnectionString;

builder.Services.AddDbContextFactory<RoomDbContext>(options =>
    options.UseMySQL(connectionString, mysql => mysql.EnableRetryOnFailure()));
builder.Services.AddSingleton<IRoomRepository, MySqlRoomRepository>();
builder.Services.AddHealthChecks()
    .AddCheck<RoomDatabaseHealthCheck>("room-database", tags: ["ready"]);
builder.Services.AddSingleton<IRoomLifecycle, RoomLifecycle>();
builder.Services.AddSingleton<IRoomCodeGenerator, RoomCodeGenerator>();
builder.Services.AddSingleton<IServerCallbackTokenFactory, ServerCallbackTokenFactory>();
builder.Services.AddSingleton<IRoomJoinTicketService, RoomJoinTicketService>();
builder.Services.AddSingleton<IPlayerAuthenticator, PlayFabSessionTicketAuthenticator>();
builder.Services.AddSingleton<IPhotonRegionMapper, PhotonRegionMapper>();

GameServerOptions hostingOptions = builder.Configuration
    .GetSection(GameServerOptions.SectionName)
    .Get<GameServerOptions>() ?? new GameServerOptions();
if (hostingOptions.HostingMode == GameServerHostingMode.PlayFab)
{
    builder.Services.AddSingleton<IPlayFabServerAllocator, PlayFabServerAllocator>();
    builder.Services.AddSingleton<IGameServerAllocator>(serviceProvider =>
        serviceProvider.GetRequiredService<IPlayFabServerAllocator>());
}
else
{
    builder.Services.AddSingleton<IGameServerAllocator, LocalGameServerAllocator>();
}

builder.Services.AddSingleton<IRoomService, RoomService>();
builder.Services.AddHostedService<RoomCleanupService>();

WebApplication app = builder.Build();

if (trustForwardedHeaders)
    app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseRateLimiter();
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("ready")
});
app.MapHealthChecks("/health", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("ready")
});
app.MapControllers();
app.Run();
