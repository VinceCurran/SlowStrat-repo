using Microsoft.EntityFrameworkCore;

namespace SlackStrategyGame.GameLogic;

public class GameEventsDbContext : DbContext
{
    public DbSet<PersistedEvent> FiredEvents { get; set; } = null!;
    public DbSet<PendingEvent> PendingEvents { get; set; } = null!;

    public GameEventsDbContext(DbContextOptions<GameEventsDbContext> options) : base(options) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PersistedEvent>(b =>
        {
            b.HasKey(e => e.Id);
            b.ToTable("fired_events");
        });

        modelBuilder.Entity<PendingEvent>(b =>
        {
            b.HasKey(e => e.Id);
            b.ToTable("pending_events");
        });
    }
}
