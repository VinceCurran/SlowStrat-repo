using System;
using System.Collections.Generic;

namespace SlackStrategyGame.GameLogic;

public class EventScheduler
{
    private readonly PriorityQueue<GameEvent, DateTime> _queue = new();
    private readonly List<GameEvent> _unpersisted = new();
    private readonly List<GameEvent> _cancelled = new();

    public void Schedule(GameEvent gameEvent)
    {
        _queue.Enqueue(gameEvent, gameEvent.ScheduledTime);
        _unpersisted.Add(gameEvent);
    }

    public void Cancel(GameEvent gameEvent)
    {
        _queue.Remove(gameEvent, out _, out _);
        // If it was never saved there is nothing to delete from the pending store.
        if (!_unpersisted.Remove(gameEvent)) _cancelled.Add(gameEvent);
    }

    // Returns cancelled events since the last call, for removal from the pending store.
    public IReadOnlyList<GameEvent> CancelledEvents()
    {
        var snapshot = new List<GameEvent>(_cancelled);
        _cancelled.Clear();
        return snapshot;
    }

    public IEnumerable<GameEvent> GetDueEvents(DateTime now)
    {
        while (_queue.TryPeek(out _, out var time) && time <= now)
            yield return _queue.Dequeue();
    }

    // Returns events added since the last call (e.g. by triggers) so GameEngine
    // can persist them. Clears the buffer after returning.
    public IReadOnlyList<GameEvent> UnpersistedEvents()
    {
        var snapshot = new List<GameEvent>(_unpersisted);
        _unpersisted.Clear();
        return snapshot;
    }
}
