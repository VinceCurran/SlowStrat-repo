using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace SlackStrategyGame.GameLogic;

public class GameEngine
{
    private readonly GameState _state;
    private readonly IGameNotifier _notifier;
    private readonly IEventStore _eventStore;

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public GameEngine(GameState state, IGameNotifier notifier, IEventStore eventStore)
    {
        _state = state;
        _notifier = notifier;
        _eventStore = eventStore;
    }

    // Called by GameLoopService before the tick loop starts.
    // Replays fired events to rebuild state; restores pending events to the scheduler.
    // Seeds initial state only on first run (empty event store).
    public async Task InitializeAsync()
    {
        var fired = await _eventStore.LoadFiredEventsAsync();

        if (fired.Count == 0)
        {
            await SeedInitialStateAsync();
            return;
        }

        foreach (var stored in fired)
            ReplayFiredEvent(stored);

        var pending = await _eventStore.LoadPendingEventsAsync();
        foreach (var p in pending)
        {
            var gameEvent = GameEventSerializer.Deserialize(p.EventType, p.Payload);
            _state.Scheduler.Schedule(gameEvent);
        }
    }

    // Called by SlackCommandHandler when a player sends /order.
    public async Task<string> DispatchOrderAsync(string slackUserId, string recipientId, string content)
    {
        var king = _state.Entities.AllOf<King>()
            .FirstOrDefault(k => k.SlackUserId == slackUserId);
        if (king == null) return "No kingdom found for your account.";

        var recipient = _state.Entities.Get(recipientId);
        if (recipient == null) return $"Unknown entity '{recipientId}'.";

        var travelDays = _state.Map.ShortestTravelTime(king.Location, recipient.Location) ?? 1.0;
        var message = new Message(king.Id, recipientId, content, _state.Clock.Now);
        var messenger = new Messenger(
            Guid.NewGuid().ToString(), king.FactionId, king.Location, message, recipientId);

        _state.Entities.Register(messenger);

        await LogEntityRegisteredAsync(messenger);

        var arriveEvent = new MessengerArrivesEvent(
            recipientId, messenger.Id, message, _state.Clock.After(travelDays));

        _state.Scheduler.Schedule(arriveEvent);
        await _eventStore.SavePendingAsync(ToPendingEvent(arriveEvent));

        return $"Order dispatched. Messenger reaches {recipientId} in {travelDays:F1} game-days.";
    }

    // Called by GameLoopService on each tick.
    public async Task ProcessDueEventsAsync()
    {
        foreach (var gameEvent in _state.Scheduler.GetDueEvents(_state.Clock.Now))
            await ProcessEventAsync(gameEvent);
    }

    private async Task ProcessEventAsync(GameEvent gameEvent)
    {
        await _eventStore.RemovePendingAsync(gameEvent.Id);

        switch (gameEvent)
        {
            case MessengerArrivesEvent e:
                await HandleMessengerArrivesAsync(e);
                break;
            case EntityArrivesEvent e:
                await HandleEntityArrivesAsync(e);
                break;
        }
    }

    private async Task HandleMessengerArrivesAsync(MessengerArrivesEvent e)
    {
        var messenger = _state.Entities.Get<Messenger>(e.MessengerId);
        if (messenger == null || !messenger.IsAlive) return;

        var recipient = _state.Entities.Get(e.TargetEntityId);
        if (recipient == null) return;

        messenger.Location = recipient.Location;

        await _eventStore.AppendFiredAsync(new PersistedEvent
        {
            OccurredAt = _state.Clock.Now,
            EventType = "MessengerArrived",
            Payload = JsonSerializer.Serialize(new { e.MessengerId, RecipientId = e.TargetEntityId })
        });

        // Fire triggers — triggers may schedule new events via state.Scheduler
        // We intercept scheduler additions to also persist them
        recipient.HandleEvent(e, _state);
        await PersistNewlyScheduledEventsAsync();

        if (recipient is King king)
            await _notifier.NotifyAsync(king.SlackUserId,
                $"Message from {e.Message.SenderId}: {e.Message.Content}");
    }

    private async Task HandleEntityArrivesAsync(EntityArrivesEvent e)
    {
        var entity = _state.Entities.Get(e.TargetEntityId);
        var destination = _state.Map.GetRegion(e.DestinationRegionName);
        if (entity == null || destination == null) return;

        entity.Location = destination;

        await _eventStore.AppendFiredAsync(new PersistedEvent
        {
            OccurredAt = _state.Clock.Now,
            EventType = "EntityArrived",
            Payload = JsonSerializer.Serialize(new { EntityId = e.TargetEntityId, e.DestinationRegionName })
        });

        entity.HandleEvent(e, _state);
        await PersistNewlyScheduledEventsAsync();

        var king = _state.Entities.AllOf<King>()
            .FirstOrDefault(k => k.FactionId == entity.FactionId);
        if (king != null)
            await _notifier.NotifyAsync(king.SlackUserId,
                $"{entity.Id} has arrived at {destination.Name}.");
    }

    // After triggers run they may have added events to the scheduler.
    // Snapshot and persist anything not yet in the pending store.
    private async Task PersistNewlyScheduledEventsAsync()
    {
        foreach (var pending in _state.Scheduler.UnpersistedEvents())
            await _eventStore.SavePendingAsync(ToPendingEvent(pending));
    }

    // ── Replay ───────────────────────────────────────────────────────────────

    private void ReplayFiredEvent(PersistedEvent stored)
    {
        switch (stored.EventType)
        {
            case "EntityRegistered":
            {
                var r = JsonSerializer.Deserialize<EntityRegisteredPayload>(stored.Payload, JsonOptions)!;
                var location = _state.Map.GetRegion(r.LocationName)!;
                Entity entity = r.EntityType switch
                {
                    "King"      => new King(r.Id, r.FactionId, location, r.SlackUserId!),
                    "General"   => new General(r.Id, r.FactionId, location),
                    "Army"      => new Army(r.Id, r.FactionId, location, r.Size),
                    "Messenger" => new Messenger(r.Id, r.FactionId, location,
                                      new Message(r.MessageSenderId!, r.MessageRecipientId!,
                                          r.MessageContent!, r.MessageSentAt!.Value, r.MessageId),
                                      r.DestinationEntityId!),
                    _ => throw new InvalidOperationException($"Unknown entity type: {r.EntityType}")
                };
                _state.Entities.Register(entity);
                break;
            }
            case "MessengerArrived":
            {
                var r = JsonSerializer.Deserialize<MessengerArrivedPayload>(stored.Payload, JsonOptions)!;
                var messenger  = _state.Entities.Get<Messenger>(r.MessengerId);
                var recipient  = _state.Entities.Get(r.RecipientId);
                if (messenger != null && recipient != null)
                    messenger.Location = recipient.Location;
                break;
            }
            case "EntityArrived":
            {
                var r = JsonSerializer.Deserialize<EntityArrivedPayload>(stored.Payload, JsonOptions)!;
                var entity = _state.Entities.Get(r.EntityId);
                var dest   = _state.Map.GetRegion(r.DestinationRegionName);
                if (entity != null && dest != null)
                    entity.Location = dest;
                break;
            }
            case "MessengerKilled":
            {
                var r = JsonSerializer.Deserialize<MessengerKilledPayload>(stored.Payload, JsonOptions)!;
                _state.Entities.Get<Messenger>(r.MessengerId)?.Kill();
                break;
            }
        }
    }

    // ── Seeding ──────────────────────────────────────────────────────────────

    public async Task<string> RecruitGeneralAsync(string slackUserId, string generalName)
    {
        var king = _state.Entities.AllOf<King>().FirstOrDefault(k => k.SlackUserId == slackUserId);
        if (king == null) return "No kingdom found for your account.";

        if (_state.Entities.AllOf<General>().Any(g => g.FactionId == king.FactionId))
            return "You already have a general. More can be recruited later.";

        if (string.IsNullOrWhiteSpace(generalName))
            return "Provide a name: recruit general [name]";

        if (generalName.Length > 24)
            return "Name too long (max 24 characters).";

        var entityId = $"General {generalName}";
        if (_state.Entities.Get(entityId) != null)
            return $"A general named '{generalName}' already exists.";

        var general = new General(entityId, king.FactionId, king.Location);
        _state.Entities.Register(general);
        await LogEntityRegisteredAsync(general);

        return $"*{entityId}* has joined your cause at {king.Location.Name}.";
    }

    private async Task SeedInitialStateAsync()
    {
        var start = _state.Map.GetRegion("Cenél nEógain Lár")!;
        var king  = new King("KingFrederick", "Uí Néill", start, slackUserId: "PLACEHOLDER");

        _state.Entities.Register(king);
        await LogEntityRegisteredAsync(king);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private async Task LogEntityRegisteredAsync(Entity entity)
    {
        var payload = entity switch
        {
            King k => JsonSerializer.Serialize(new EntityRegisteredPayload(
                k.Id, "King", k.FactionId, k.Location.Name, SlackUserId: k.SlackUserId)),
            General g => JsonSerializer.Serialize(new EntityRegisteredPayload(
                g.Id, "General", g.FactionId, g.Location.Name)),
            Army a => JsonSerializer.Serialize(new EntityRegisteredPayload(
                a.Id, "Army", a.FactionId, a.Location.Name, Size: a.Size)),
            Messenger m => JsonSerializer.Serialize(new EntityRegisteredPayload(
                m.Id, "Messenger", m.FactionId, m.Location.Name,
                MessageId: m.Payload.Id,
                MessageSenderId: m.Payload.SenderId,
                MessageRecipientId: m.Payload.RecipientId,
                MessageContent: m.Payload.Content,
                MessageSentAt: m.Payload.SentAt,
                DestinationEntityId: m.DestinationEntityId)),
            _ => throw new InvalidOperationException($"Unknown entity type: {entity.GetType().Name}")
        };

        await _eventStore.AppendFiredAsync(new PersistedEvent
        {
            OccurredAt = _state.Clock.Now,
            EventType = "EntityRegistered",
            Payload = payload
        });
    }

    private static PendingEvent ToPendingEvent(GameEvent e) => new()
    {
        Id            = e.Id,
        ScheduledTime = e.ScheduledTime,
        EventType     = e.GetType().Name,
        Payload       = GameEventSerializer.Serialize(e)
    };

    // ── Payload records (for JSON deserialization) ────────────────────────────

    private record EntityRegisteredPayload(
        string Id, string EntityType, string FactionId, string LocationName,
        string? SlackUserId = null, int Size = 0,
        string? MessageId = null, string? MessageSenderId = null,
        string? MessageRecipientId = null, string? MessageContent = null,
        DateTime? MessageSentAt = null, string? DestinationEntityId = null);

    private record MessengerArrivedPayload(string MessengerId, string RecipientId);
    private record EntityArrivedPayload(string EntityId, string DestinationRegionName);
    private record MessengerKilledPayload(string MessengerId);
}
