using System;

namespace SlackStrategyGame.GameLogic;

public abstract class GameEvent
{
    public string TargetEntityId { get; }
    public DateTime ScheduledTime { get; }

    protected GameEvent(string targetEntityId, DateTime scheduledTime)
    {
        TargetEntityId = targetEntityId;
        ScheduledTime = scheduledTime;
    }
}

// A messenger has arrived at its destination and delivers their message.
public class MessengerArrivesEvent : GameEvent
{
    public string MessengerId { get; }
    public Message Message { get; }

    public MessengerArrivesEvent(string recipientId, string messengerId, Message message, DateTime scheduledTime)
        : base(recipientId, scheduledTime)
    {
        MessengerId = messengerId;
        Message = message;
    }
}

// An entity (general, army) has completed a march and arrived at a region.
public class EntityArrivesEvent : GameEvent
{
    public string DestinationRegionName { get; }

    public EntityArrivesEvent(string entityId, string destinationRegionName, DateTime scheduledTime)
        : base(entityId, scheduledTime)
    {
        DestinationRegionName = destinationRegionName;
    }
}
