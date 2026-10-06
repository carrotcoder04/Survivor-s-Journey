using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SurvivorJourney.Backend.Infrastructure.Persistence;

/// <summary>
/// Creates a design-time MySQL context for EF Core migration tooling.
/// </summary>
public sealed class RoomDbContextFactory : IDesignTimeDbContextFactory<RoomDbContext>
{
    public RoomDbContext CreateDbContext(string[] args)
    {
        string connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Rooms")
            ?? "Server=localhost;Port=3306;Database=survivorjourney;User ID=survivorjourney;Password=change-me-local;Pooling=true";
        DbContextOptions<RoomDbContext> options = new DbContextOptionsBuilder<RoomDbContext>()
            .UseMySQL(connectionString, mysql => mysql.EnableRetryOnFailure())
            .Options;
        return new RoomDbContext(options);
    }
}
