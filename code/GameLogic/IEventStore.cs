using System.Collections.Generic;
using System.Threading.Tasks;

namespace SlackStrategyGame.GameLogic;

public interface IEventStore
{
    // Append to the fired event log (append-only, never deleted)
    Task AppendFiredAsync(PersistedEvent evt);

    // Pending events — added when scheduled, removed when fired
    Task SavePendingAsync(PendingEvent evt);
    Task RemovePendingAsync(string id);

    // Startup: replay fired events to rebuild state, restore pending to scheduler
    Task<IReadOnlyList<PersistedEvent>> LoadFiredEventsAsync();
    Task<IReadOnlyList<PendingEvent>> LoadPendingEventsAsync();
}
