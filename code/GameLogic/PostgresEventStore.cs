using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace SlackStrategyGame.GameLogic;

public class PostgresEventStore : IEventStore
{
    private readonly IDbContextFactory<GameEventsDbContext> _factory;

    public PostgresEventStore(IDbContextFactory<GameEventsDbContext> factory)
    {
        _factory = factory;
        EnsureSchema();
    }

    private void EnsureSchema()
    {
        using var db = _factory.CreateDbContext();
        db.Database.EnsureCreated();
    }

    public async Task AppendFiredAsync(PersistedEvent evt)
    {
        await using var db = await _factory.CreateDbContextAsync();
        db.FiredEvents.Add(evt);
        await db.SaveChangesAsync();
    }

    public async Task SavePendingAsync(PendingEvent evt)
    {
        await using var db = await _factory.CreateDbContextAsync();
        db.PendingEvents.Add(evt);
        await db.SaveChangesAsync();
    }

    public async Task RemovePendingAsync(string id)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var evt = await db.PendingEvents.FindAsync(id);
        if (evt != null)
        {
            db.PendingEvents.Remove(evt);
            await db.SaveChangesAsync();
        }
    }

    public async Task<IReadOnlyList<PersistedEvent>> LoadFiredEventsAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await db.FiredEvents.OrderBy(e => e.OccurredAt).ToListAsync();
    }

    public async Task<IReadOnlyList<PendingEvent>> LoadPendingEventsAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await db.PendingEvents.OrderBy(e => e.ScheduledTime).ToListAsync();
    }
}
