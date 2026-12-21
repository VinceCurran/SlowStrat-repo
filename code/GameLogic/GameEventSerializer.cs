using System;
using System.Collections.Generic;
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
                e.RegionName,
                e.ScheduledTime,
                Message = new
                {
                    e.Message.Id,
                    e.Message.SenderId,
                    e.Message.RecipientId,
                    e.Message.Content,
                    e.Message.SentAt,
                    e.Message.Report,
                    e.Message.Lineage,
                    Purpose = e.Message.Purpose.ToString(),
                    e.Message.Silver
                }
            }),
            EntityArrivesEvent e => JsonSerializer.Serialize(new
            {
                e.Id,
                e.TargetEntityId,
                e.DestinationRegionName,
                e.FinalDestinationName,
                e.ScheduledTime
            }),
            MessengerPassesEvent e => JsonSerializer.Serialize(new
            {
                e.Id,
                e.TargetEntityId,
                e.RegionName,
                e.TowardName,
                e.ScheduledTime
            }),
            NpcRepliesEvent e => JsonSerializer.Serialize(new { e.Id, e.TargetEntityId, e.ToId, e.ScheduledTime }),
            AgentWorksEvent or AgentLostNewsEvent or NpcThinksEvent or RebellionEvent => JsonSerializer.Serialize(new
            {
                gameEvent.Id,
                gameEvent.TargetEntityId,
                gameEvent.ScheduledTime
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
                var msg = new Message(d.Message.SenderId, d.Message.RecipientId, d.Message.Content, d.Message.SentAt, d.Message.Id, d.Message.Report, d.Message.Lineage,
                    Enum.TryParse<Purpose>(d.Message.Purpose, out var purpose) ? purpose : Purpose.None, d.Message.Silver);
                return new MessengerArrivesEvent(d.TargetEntityId, d.MessengerId, msg, d.ScheduledTime, d.Id, d.RegionName);
            }
            case nameof(EntityArrivesEvent):
            {
                var d = JsonSerializer.Deserialize<EntityArrivesDto>(payload, Options)!;
                return new EntityArrivesEvent(d.TargetEntityId, d.DestinationRegionName, d.ScheduledTime, d.Id, d.FinalDestinationName);
            }
            case nameof(MessengerPassesEvent):
            {
                var d = JsonSerializer.Deserialize<MessengerPassesDto>(payload, Options)!;
                return new MessengerPassesEvent(d.TargetEntityId, d.RegionName, d.TowardName, d.ScheduledTime, d.Id);
            }
            case nameof(AgentWorksEvent):
            {
                var d = JsonSerializer.Deserialize<AgentEventDto>(payload, Options)!;
                return new AgentWorksEvent(d.TargetEntityId, d.ScheduledTime, d.Id);
            }
            case nameof(AgentLostNewsEvent):
            {
                var d = JsonSerializer.Deserialize<AgentEventDto>(payload, Options)!;
                return new AgentLostNewsEvent(d.TargetEntityId, d.ScheduledTime, d.Id);
            }
            case nameof(NpcThinksEvent):
            {
                var d = JsonSerializer.Deserialize<AgentEventDto>(payload, Options)!;
                return new NpcThinksEvent(d.TargetEntityId, d.ScheduledTime, d.Id);
            }
            case nameof(RebellionEvent):
            {
                var d = JsonSerializer.Deserialize<AgentEventDto>(payload, Options)!;
                return new RebellionEvent(d.TargetEntityId, d.ScheduledTime, d.Id);
            }
            case nameof(NpcRepliesEvent):
            {
                var d = JsonSerializer.Deserialize<NpcRepliesDto>(payload, Options)!;
                return new NpcRepliesEvent(d.TargetEntityId, d.ToId, d.ScheduledTime, d.Id);
            }
            default:
                throw new InvalidOperationException($"Unknown event type: {eventType}");
        }
    }

    private record MessageDto(string Id, string SenderId, string RecipientId, string Content, DateTime SentAt, List<Sighting>? Report = null, List<string>? Lineage = null, string? Purpose = null, double Silver = 0);
    private record MessengerArrivesDto(string Id, string TargetEntityId, string MessengerId, DateTime ScheduledTime, MessageDto Message, string? RegionName = null);
    private record MessengerPassesDto(string Id, string TargetEntityId, string RegionName, string TowardName, DateTime ScheduledTime);
    private record NpcRepliesDto(string Id, string TargetEntityId, string ToId, DateTime ScheduledTime);
    private record AgentEventDto(string Id, string TargetEntityId, DateTime ScheduledTime);
    private record EntityArrivesDto(string Id, string TargetEntityId, string DestinationRegionName, DateTime ScheduledTime, string? FinalDestinationName = null);
}
