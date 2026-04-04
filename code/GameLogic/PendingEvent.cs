using System;

namespace SlackStrategyGame.GameLogic;

// A GameEvent that is scheduled but has not yet fired.
// Persisted so the scheduler can be restored after a restart.
public class PendingEvent
{
    public string Id { get; init; } = "";
    public DateTime ScheduledTime { get; init; }
    public string EventType { get; init; } = "";
    public string Payload { get; init; } = "";
}
