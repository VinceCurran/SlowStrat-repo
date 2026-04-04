using System;
using System.Text.Json;

namespace SlackStrategyGame.GameLogic;

public static class GameEventSerializer
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public static string Serialize(GameEvent gameEvent) =>
        gameEvent switch
        {
            MessengerArrivesEvent e => JsonSerializer.Serialize(new
            {
                e.Id,
                e.TargetEntityId,
                e.MessengerId,
                e.ScheduledTime,
                Message = new
                {
                    e.Message.Id,
                    e.Message.SenderId,
                    e.Message.RecipientId,
                    e.Message.Content,
                    e.Message.SentAt
                }
            }),
            EntityArrivesEvent e => JsonSerializer.Serialize(new
            {
                e.Id,
                e.TargetEntityId,
                e.DestinationRegionName,
                e.ScheduledTime
            }),
            _ => throw new InvalidOperationException($"Cannot serialize event type: {gameEvent.GetType().Name}")
        };

    public static GameEvent Deserialize(string eventType, string payload)
    {
        switch (eventType)
        {
            case nameof(MessengerArrivesEvent):
            {
                var d = JsonSerializer.Deserialize<MessengerArrivesDto>(payload, Options)!;
                var msg = new Message(d.Message.SenderId, d.Message.RecipientId, d.Message.Content, d.Message.SentAt, d.Message.Id);
                return new MessengerArrivesEvent(d.TargetEntityId, d.MessengerId, msg, d.ScheduledTime, d.Id);
            }
            case nameof(EntityArrivesEvent):
            {
                var d = JsonSerializer.Deserialize<EntityArrivesDto>(payload, Options)!;
                return new EntityArrivesEvent(d.TargetEntityId, d.DestinationRegionName, d.ScheduledTime, d.Id);
            }
            default:
                throw new InvalidOperationException($"Unknown event type: {eventType}");
        }
    }

    private record MessageDto(string Id, string SenderId, string RecipientId, string Content, DateTime SentAt);
    private record MessengerArrivesDto(string Id, string TargetEntityId, string MessengerId, DateTime ScheduledTime, MessageDto Message);
    private record EntityArrivesDto(string Id, string TargetEntityId, string DestinationRegionName, DateTime ScheduledTime);
}
