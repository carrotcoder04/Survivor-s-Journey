using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using SurvivorJourney.Backend.Configuration;
using SurvivorJourney.Backend.Domain.Rooms;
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

builder.Services.Configure<GameServerOptions>(
    builder.Configuration.GetSection(GameServerOptions.SectionName));
RateLimitOptions rateLimits = builder.Configuration.GetSection(RateLimitOptions.SectionName).Get<RateLimitOptions>()
    ?? new RateLimitOptions();
builder.Services.AddControllers().AddJsonOptions(options =>
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddRateLimiter(options =>
{
    // Quotas are per player (falling back to IP), never global, so one client cannot
    // exhaust room creation/join for everyone else.
    options.AddPolicy("room-create", context =>
        PlayerRateLimitPartition.Create(context, "create", rateLimits.RoomCreatePerPlayerPerMinute));
    options.AddPolicy("room-status", context =>
        PlayerRateLimitPartition.Create(context, "status", rateLimits.RoomStatusPerPlayerPerMinute));
    options.AddPolicy("room-join", context =>
        PlayerRateLimitPartition.Create(context, "join", rateLimits.RoomJoinPerPlayerPerMinute));
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IRoomRepository, InMemoryRoomRepository>();
builder.Services.AddSingleton<IRoomLifecycle, RoomLifecycle>();
builder.Services.AddSingleton<IRoomCodeGenerator, RoomCodeGenerator>();
builder.Services.AddSingleton<IServerCallbackTokenFactory, ServerCallbackTokenFactory>();
builder.Services.AddSingleton<IRoomJoinTicketService, RoomJoinTicketService>();
builder.Services.AddSingleton<IPlayerAuthenticator, LocalPlayerAuthenticator>();
builder.Services.AddSingleton<IPhotonRegionMapper, PhotonRegionMapper>();
builder.Services.AddSingleton<IGameServerAllocator, LocalGameServerAllocator>();

builder.Services.AddSingleton<IRoomService, RoomService>();
builder.Services.AddHostedService<RoomCleanupService>();
builder.Services.AddHealthChecks()
    .AddCheck<RoomBackendReadinessCheck>("room-backend", tags: ["ready"]);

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

public partial class Program;
