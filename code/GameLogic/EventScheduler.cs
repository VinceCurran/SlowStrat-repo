using System;
using System.Collections.Generic;

namespace SlackStrategyGame.GameLogic;

public class EventScheduler
{
    private readonly PriorityQueue<GameEvent, DateTime> _queue = new();

    public void Schedule(GameEvent gameEvent)
    {
        _queue.Enqueue(gameEvent, gameEvent.ScheduledTime);
    }

    public IEnumerable<GameEvent> GetDueEvents(DateTime now)
    {
        while (_queue.TryPeek(out var _, out var time) && time <= now)
        {
            yield return _queue.Dequeue();
        }
    }
}
