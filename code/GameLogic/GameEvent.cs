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
