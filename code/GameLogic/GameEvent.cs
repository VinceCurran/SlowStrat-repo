using System;

namespace SlackStrategyGame.GameLogic;

public abstract class GameEvent
{
    public string Id { get; }
    public string TargetEntityId { get; }
    public DateTime ScheduledTime { get; }

    protected GameEvent(string targetEntityId, DateTime scheduledTime, string? id = null)
    {
        Id = id ?? Guid.NewGuid().ToString();
        TargetEntityId = targetEntityId;
        ScheduledTime = scheduledTime;
    }
}

// A messenger has arrived at its destination and delivers their message.
public class MessengerArrivesEvent : GameEvent
{
    public string MessengerId { get; }
    public Message Message { get; }

    // Where the messenger is riding to. The recipient may have left by the time they get there.
    // Null in games saved before messengers had to find people.
    public string? RegionName { get; }

    public MessengerArrivesEvent(string recipientId, string messengerId, Message message, DateTime scheduledTime, string? id = null, string? regionName = null)
        : base(recipientId, scheduledTime, id)
    {
        MessengerId = messengerId;
        Message = message;
        RegionName = regionName;
    }
}

// A messenger rides through a place on the way to where they are bound.
public class MessengerPassesEvent : GameEvent
{
    public string RegionName { get; }
    public string TowardName { get; }

    public MessengerPassesEvent(string messengerId, string regionName, string towardName, DateTime scheduledTime, string? id = null)
        : base(messengerId, scheduledTime, id)
    {
        RegionName = regionName;
        TowardName = towardName;
    }
}

// An envoy or spy has spent another game-day at a rival's court, or embedded in a settlement.
public class AgentWorksEvent : GameEvent
{
    public AgentWorksEvent(string agentId, DateTime scheduledTime, string? id = null)
        : base(agentId, scheduledTime, id) { }
}

// Word that a spy was caught has travelled back to the ruler they served.
public class AgentLostNewsEvent : GameEvent
{
    public AgentLostNewsEvent(string agentId, DateTime scheduledTime, string? id = null)
        : base(agentId, scheduledTime, id) { }
}

// Another game-day has passed for a character: they take stock and decide what to do.
public class NpcThinksEvent : GameEvent
{
    public NpcThinksEvent(string npcId, DateTime scheduledTime, string? id = null)
        : base(npcId, scheduledTime, id) { }
}

// A character has had time to think over a ruler's letter, and answers it.
public class NpcRepliesEvent : GameEvent
{
    public string ToId { get; }

    public NpcRepliesEvent(string npcId, string toId, DateTime scheduledTime, string? id = null)
        : base(npcId, scheduledTime, id) => ToId = toId;
}

// The rebels camped outside the king's seat make their move.
public class RebellionEvent : GameEvent
{
    public RebellionEvent(string leaderId, DateTime scheduledTime, string? id = null)
        : base(leaderId, scheduledTime, id) { }
}

// An entity (general, army) has completed one leg of a march and arrived at a region.
public class EntityArrivesEvent : GameEvent
{
    public string DestinationRegionName { get; }

    // Where the whole march ends. Null in games saved before marches were split into legs.
    public string? FinalDestinationName { get; }

    public bool IsLastLeg => FinalDestinationName == null || FinalDestinationName == DestinationRegionName;

    public EntityArrivesEvent(string entityId, string destinationRegionName, DateTime scheduledTime, string? id = null, string? finalDestinationName = null)
        : base(entityId, scheduledTime, id)
    {
        DestinationRegionName = destinationRegionName;
        FinalDestinationName = finalDestinationName;
    }
}
