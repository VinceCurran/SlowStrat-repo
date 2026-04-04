using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SlackStrategyGame.GameLogic;

public class InMemoryEventStore : IEventStore
{
    private readonly List<PersistedEvent> _fired = new();
    private readonly Dictionary<string, PendingEvent> _pending = new();

    public Task AppendFiredAsync(PersistedEvent evt)
    {
        _fired.Add(evt);
        return Task.CompletedTask;
    }

    public Task SavePendingAsync(PendingEvent evt)
    {
        _pending[evt.Id] = evt;
        return Task.CompletedTask;
    }

    public Task RemovePendingAsync(string id)
    {
        _pending.Remove(id);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<PersistedEvent>> LoadFiredEventsAsync() =>
        Task.FromResult<IReadOnlyList<PersistedEvent>>(_fired.OrderBy(e => e.OccurredAt).ToList());

    public Task<IReadOnlyList<PendingEvent>> LoadPendingEventsAsync() =>
        Task.FromResult<IReadOnlyList<PendingEvent>>(_pending.Values.OrderBy(e => e.ScheduledTime).ToList());
}
