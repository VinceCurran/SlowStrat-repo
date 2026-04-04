using System;

namespace SlackStrategyGame.GameLogic;

// An event that has already fired — the append-only game history log.
public class PersistedEvent
{
    public string Id { get; init; } = Guid.NewGuid().ToString();
    public DateTime OccurredAt { get; init; }
    public string EventType { get; init; } = "";
    public string Payload { get; init; } = "";
}
