using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Text.Json;
using System.Threading.Tasks;

namespace SlackStrategyGame.GameLogic;

public class GameEngine
{
    private readonly GameState _state;
    private readonly IGameNotifier _notifier;
    private readonly IEventStore _eventStore;

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    // Slack messages and the game loop run on different threads; every change to state goes through this gate.
    private readonly SemaphoreSlim _gate = new(1, 1);

    // Kings seeded before players could join have no Slack user and are never notified.
    public const string NoPlayer = "PLACEHOLDER";

    private static readonly Regex RulerName = new(@"^[\p{L}][\p{L}' -]{0,23}$");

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
        await _gate.WaitAsync();
        try { await InitializeCoreAsync(); }
        finally { _gate.Release(); }
    }

    private async Task InitializeCoreAsync()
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
        // These came from the pending store, so they're already persisted.
        _state.Scheduler.UnpersistedEvents();
    }

    // ── Player commands ──────────────────────────────────────────────────────

    public King? FindKingForUser(string slackUserId) =>
        _state.Entities.AllOf<King>().FirstOrDefault(k => k.SlackUserId == slackUserId);

    // A new player claims an unruled tuath and becomes its king.
    public async Task<string> JoinAsync(string slackUserId, string name)
    {
        await _gate.WaitAsync();
        try
        {
            var existing = FindKingForUser(slackUserId);
            if (existing != null)
                return $"You already rule *{existing.FactionId}* as {existing.Id}, seated at {existing.Location.Name}.";

            name = Regex.Replace(name ?? "", @"\s+", " ").Trim();
            if (name.StartsWith("King ", StringComparison.OrdinalIgnoreCase)) name = name[5..].Trim();
            if (name.Length == 0)
                return "Choose a name for your ruler: join [name]  e.g. join Aodh";
            if (!RulerName.IsMatch(name))
                return "Ruler names must start with a letter, use only letters, spaces, hyphens or apostrophes, and be at most 24 characters.";

            var kingId = $"King {name}";
            if (_state.Entities.Get(kingId) != null || FindKing(kingId) != null)
                return $"There is already a ruler called {kingId}. Choose another name.";

            var homeland = PickFreeTuath();
            if (homeland == null)
                return "Every kingdom on the map is already ruled. Ask an admin to start a new game.";

            var seat = Map.SeatOf(homeland);
            var king = new King(kingId, homeland.Name, seat, slackUserId);
            _state.Entities.Register(king);
            ClaimHomeland(king);
            await LogEntityRegisteredAsync(king);

            return $"You are now *{kingId}* of *{homeland.Name}* in {homeland.Province.Name}, seated at {seat.Name}.\n" +
                   "Everything you send me here is private. Other rulers only hear from you through messengers.\n" +
                   "Next: *recruit general [name]*, then *show rulers* to see who else is playing.";
        }
        finally { _gate.Release(); }
    }

    // A king sends an order to one of their own entities (generals, armies).
    public async Task<string> DispatchOrderAsync(string slackUserId, string recipientName, string content)
    {
        await _gate.WaitAsync();
        try
        {
            var king = FindKingForUser(slackUserId);
            if (king == null) return NotJoined;

            var recipient = FindEntity(recipientName);
            if (recipient == null || recipient is Messenger) return $"Unknown recipient '{recipientName}'.";
            if (recipient is King)
                return "Rulers don't take orders. Use *send [ruler]: [message]* to send them a messenger.";
            if (recipient.FactionId != king.FactionId)
                return $"{recipient.Id} does not serve you.";

            // Check a march order now, so a misspelt place fails here rather than silently in the field,
            // and write the place's full name into the order.
            string? marchNote = null;
            if (content.StartsWith(MoveOrderTrigger.Prefix, StringComparison.OrdinalIgnoreCase))
            {
                var place = content[MoveOrderTrigger.Prefix.Length..].Trim();
                var lookup = _state.Map.ResolveRegion(place);
                if (lookup.Region == null) return Map.DescribeFailure(place, lookup);

                var route = _state.Map.ShortestPath(recipient.Location, lookup.Region);
                if (route == null) return $"There's no way from {recipient.Location.Name} to {lookup.Region.Name}.";

                content = MoveOrderTrigger.Prefix + lookup.Region.Name;
                marchNote = route.Days == 0
                    ? $" {recipient.Id} is already at {lookup.Region.Name}."
                    : $" From {recipient.Location.Name}, the march to {lookup.Region.Name} takes about {route.Days:F1} game-days.";
            }

            var days = await SendMessengerAsync(king, recipient, content);
            return $"Order dispatched. Messenger reaches {recipient.Id} in {days:F1} game-days.{marchNote}";
        }
        finally { _gate.Release(); }
    }

    // A king sends a letter to another king. This is the only way players can talk to each other.
    public async Task<string> SendLetterAsync(string slackUserId, string recipientName, string content)
    {
        await _gate.WaitAsync();
        try
        {
            var king = FindKingForUser(slackUserId);
            if (king == null) return NotJoined;

            if (string.IsNullOrWhiteSpace(content)) return "Your messenger needs a message to carry.";
            if (content.Length > 1000) return "That letter is too long for one messenger (max 1000 characters).";

            var recipient = FindKing(recipientName);
            if (recipient == null)
                return $"No ruler called '{recipientName}'. Type *show rulers* to see who is playing.";
            if (recipient == king) return "You can't send a messenger to yourself.";

            var days = await SendMessengerAsync(king, recipient, content);
            return $"Your messenger rides for {recipient.Id} of {recipient.FactionId}, and should arrive in {days:F1} game-days.";
        }
        finally { _gate.Release(); }
    }

    private const string NotJoined = "You don't rule a kingdom yet. Type *join [name]* to claim one.";

    private async Task<double> SendMessengerAsync(King king, Entity recipient, string content)
    {
        var travelDays = _state.Map.ShortestTravelTime(king.Location, recipient.Location) ?? 1.0;
        var message = new Message(king.Id, recipient.Id, content, _state.Clock.Now);
        var messenger = new Messenger(
            Guid.NewGuid().ToString(), king.FactionId, king.Location, message, recipient.Id);

        _state.Entities.Register(messenger);
        await LogEntityRegisteredAsync(messenger);

        var arriveEvent = new MessengerArrivesEvent(
            recipient.Id, messenger.Id, message, _state.Clock.After(travelDays));

        _state.Scheduler.Schedule(arriveEvent);
        await PersistNewlyScheduledEventsAsync();
        return travelDays;
    }

    // Exact id first ("General Aodh", "King Niall"), then the bare name ("Aodh").
    private Entity? FindEntity(string name)
    {
        name = name.Trim();
        var all = _state.Entities.All().Where(e => e is not Messenger).ToList();
        return all.FirstOrDefault(e => e.Id.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? all.FirstOrDefault(e => e.Id.Split(' ', 2) is [_, var bare] && bare.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    private King? FindKing(string name)
    {
        name = name.Trim();
        var kings = _state.Entities.AllOf<King>().ToList();
        return kings.FirstOrDefault(k => k.Id.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? kings.FirstOrDefault(k => k.Id.Equals($"King {name}", StringComparison.OrdinalIgnoreCase))
            ?? kings.FirstOrDefault(k => k.FactionId.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    // Prefer a tuath in a province where nobody else has their seat, so players start apart.
    private Tuath? PickFreeTuath()
    {
        var kings = _state.Entities.AllOf<King>().ToList();
        var free = _state.Map.AllTuatha
            .Where(t => t.TrichaCeata.Count > 0 && t.TrichaCeata.All(r => r.OwnedByFactionId == null))
            .Where(t => kings.All(k => k.FactionId != t.Name && k.Location.ParentTuath != t))
            .ToList();
        if (free.Count == 0) return null;

        var occupied = kings.Select(k => k.Location.ParentTuath?.Province).ToHashSet();
        var apart = free.Where(t => !occupied.Contains(t.Province)).ToList();
        var pool = apart.Count > 0 ? apart : free;
        return pool[Random.Shared.Next(pool.Count)];
    }

    // A player king owns every tricha cét of their home tuath. Map ownership isn't stored, so this
    // also runs when the king is replayed on restart.
    private void ClaimHomeland(King king)
    {
        if (king.SlackUserId == NoPlayer) return;
        var tuath = king.Location.ParentTuath;
        if (tuath == null || tuath.Name != king.FactionId) return;
        foreach (var region in tuath.TrichaCeata)
            region.OwnedByFactionId = king.FactionId;
    }

    // Called by GameLoopService on each tick.
    public async Task ProcessDueEventsAsync()
    {
        await _gate.WaitAsync();
        try
        {
            foreach (var gameEvent in _state.Scheduler.GetDueEvents(_state.Clock.Now).ToList())
                await ProcessEventAsync(gameEvent);
        }
        finally { _gate.Release(); }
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
        {
            var sender = _state.Entities.Get(e.Message.SenderId);
            var from = sender is King sk ? $"{sk.Id} of {sk.FactionId}" : e.Message.SenderId;
            var replyHint = sender is King ? $"\n_Reply with: send {sender.Id}: [your message]_" : "";
            await NotifyAsync(king, $":scroll: A messenger arrives from *{from}*:\n>{e.Message.Content}{replyHint}");
        }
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
            await NotifyAsync(king, $"{entity.Id} has arrived at {destination.Name}.");
    }

    // Notifications go only to the king's own private DM, never to a channel.
    private async Task NotifyAsync(King king, string message)
    {
        if (string.IsNullOrEmpty(king.SlackUserId) || king.SlackUserId == NoPlayer) return;
        await _notifier.NotifyAsync(king.SlackUserId, message);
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
                if (entity is King replayedKing) ClaimHomeland(replayedKing);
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

    // ── Recruiting ──────────────────────────────────────────────────────────────

    public async Task<string> RecruitGeneralAsync(string slackUserId, string generalName)
    {
        await _gate.WaitAsync();
        try { return await RecruitGeneralCoreAsync(slackUserId, generalName); }
        finally { _gate.Release(); }
    }

    private async Task<string> RecruitGeneralCoreAsync(string slackUserId, string generalName)
    {
        var king = FindKingForUser(slackUserId);
        if (king == null) return NotJoined;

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

    // A new game starts with an empty map; players arrive with "join".
    private Task SeedInitialStateAsync() => Task.CompletedTask;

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
