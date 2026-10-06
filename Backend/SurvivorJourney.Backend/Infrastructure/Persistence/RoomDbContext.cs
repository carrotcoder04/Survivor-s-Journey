using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace SurvivorJourney.Backend.Infrastructure.Persistence;

/// <summary>
/// Defines the MySQL schema used by the room control plane.
/// </summary>
public sealed class RoomDbContext : DbContext
{
    public RoomDbContext(DbContextOptions<RoomDbContext> options)
        : base(options)
    {
    }

    public DbSet<RoomRecord> Rooms => Set<RoomRecord>();
    public DbSet<RoomPlayerRecord> RoomPlayers => Set<RoomPlayerRecord>();
    public DbSet<ServerAllocationRecord> ServerAllocations => Set<ServerAllocationRecord>();
    public DbSet<MatchRecord> Matches => Set<MatchRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<RoomRecord>(entity =>
        {
            entity.ToTable("rooms");
            entity.HasKey(room => room.Id);
            entity.Property(room => room.RoomCode).HasMaxLength(6).IsRequired();
            entity.HasIndex(room => room.RoomCode).IsUnique();
            entity.Property(room => room.PlayFabSessionId).HasMaxLength(64).IsRequired();
            entity.HasIndex(room => room.PlayFabSessionId).IsUnique();
            entity.Property(room => room.CreatorUserId).HasMaxLength(64).IsRequired();
            entity.Property(room => room.HostingMode).HasMaxLength(32).IsRequired();
            entity.HasIndex(room => room.ServerAllocationId).IsUnique();
            entity.Property(room => room.PlayFabRegion).HasMaxLength(64).IsRequired();
            entity.Property(room => room.PhotonRegion).HasMaxLength(64).IsRequired();
            entity.Property(room => room.ServerCallbackTokenHash).HasMaxLength(128).IsRequired();
            entity.Property(room => room.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(room => room.PlayFabServerId).HasMaxLength(128);
            entity.Property(room => room.PlayFabVmId).HasMaxLength(128);
            entity.Property(room => room.ServerPublicIp).HasMaxLength(64);
            entity.Property(room => room.FailureReason).HasMaxLength(128);
            entity.Property(room => room.Version).IsConcurrencyToken();
            entity.HasIndex(room => new { room.Status, room.UpdatedAt });
            ConfigureUtcTimestamp(entity.Property(room => room.CreatedAt));
            ConfigureUtcTimestamp(entity.Property(room => room.UpdatedAt));
            ConfigureNullableUtcTimestamp(entity.Property(room => room.ReadyAt));
            ConfigureNullableUtcTimestamp(entity.Property(room => room.MatchStartedAt));
            ConfigureNullableUtcTimestamp(entity.Property(room => room.EndedAt));
        });

        modelBuilder.Entity<RoomPlayerRecord>(entity =>
        {
            entity.ToTable("room_players");
            entity.HasKey(player => player.Id);
            entity.Property(player => player.UserId).HasMaxLength(64).IsRequired();
            entity.Property(player => player.DisplayName).HasMaxLength(31).IsRequired();
            entity.HasIndex(player => new { player.RoomId, player.UserId }).IsUnique();
            entity.HasIndex(player => new { player.RoomId, player.LeftAt });
            entity.HasOne(player => player.Room)
                .WithMany(room => room.Players)
                .HasForeignKey(player => player.RoomId)
                .OnDelete(DeleteBehavior.Cascade);
            ConfigureUtcTimestamp(entity.Property(player => player.JoinedAt));
            ConfigureNullableUtcTimestamp(entity.Property(player => player.LeftAt));
        });

        modelBuilder.Entity<ServerAllocationRecord>(entity =>
        {
            entity.ToTable("server_allocations");
            entity.HasKey(allocation => allocation.Id);
            entity.Property(allocation => allocation.Provider).HasMaxLength(32).IsRequired();
            entity.Property(allocation => allocation.ProviderSessionId).HasMaxLength(128).IsRequired();
            entity.Property(allocation => allocation.State).HasMaxLength(32).IsRequired();
            entity.HasIndex(allocation => allocation.ProviderSessionId).IsUnique();
            entity.HasIndex(allocation => new { allocation.RoomId, allocation.State });
            entity.HasOne(allocation => allocation.Room)
                .WithMany(room => room.ServerAllocations)
                .HasForeignKey(allocation => allocation.RoomId)
                .OnDelete(DeleteBehavior.Cascade);
            ConfigureUtcTimestamp(entity.Property(allocation => allocation.CreatedAt));
            ConfigureUtcTimestamp(entity.Property(allocation => allocation.UpdatedAt));
        });

        modelBuilder.Entity<MatchRecord>(entity =>
        {
            entity.ToTable("matches");
            entity.HasKey(match => match.Id);
            entity.Property(match => match.Result).HasMaxLength(128);
            entity.Property(match => match.ServerId).HasMaxLength(128);
            entity.HasIndex(match => new { match.RoomId, match.StartedAt });
            entity.HasOne(match => match.Room)
                .WithMany(room => room.Matches)
                .HasForeignKey(match => match.RoomId)
                .OnDelete(DeleteBehavior.Cascade);
            ConfigureUtcTimestamp(entity.Property(match => match.StartedAt));
            ConfigureNullableUtcTimestamp(entity.Property(match => match.EndedAt));
        });
    }

    private static void ConfigureUtcTimestamp(PropertyBuilder<DateTimeOffset> property)
    {
        property.HasConversion(new ValueConverter<DateTimeOffset, DateTime>(
                value => value.UtcDateTime,
                value => new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc))))
            .HasColumnType("datetime(6)");
    }

    private static void ConfigureNullableUtcTimestamp(PropertyBuilder<DateTimeOffset?> property)
    {
        property.HasConversion(new ValueConverter<DateTimeOffset?, DateTime?>(
                value => value.HasValue ? value.Value.UtcDateTime : null,
                value => value.HasValue
                    ? new DateTimeOffset(DateTime.SpecifyKind(value.Value, DateTimeKind.Utc))
                    : null))
            .HasColumnType("datetime(6)");
    }
}
