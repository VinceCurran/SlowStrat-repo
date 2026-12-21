using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Text.Json;
using System.Threading.Tasks;

namespace SlackStrategyGame.GameLogic;

public partial class GameEngine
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

    public GameEngine(GameState state, IGameNotifier notifier, IEventStore eventStore,
        IAgentMind? mind = null, Random? dice = null, INpcMind? npcMind = null)
    {
        _mind = mind;
        _npcMind = npcMind;
        _dice = dice ?? Random.Shared;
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
        var restored = new List<GameEvent>();
        foreach (var p in pending)
        {
            var gameEvent = GameEventSerializer.Deserialize(p.EventType, p.Payload);
            _state.Scheduler.Schedule(gameEvent);
            restored.Add(gameEvent);
        }
        // These came from the pending store, so they're already persisted.
        _state.Scheduler.UnpersistedEvents();

        foreach (var leg in restored.OfType<EntityArrivesEvent>())
        {
            if (_state.Entities.Get(leg.TargetEntityId) is not { } unit) continue;
            // Older games could have two marches pending for one unit; only one can be real.
            if (unit.March != null) _state.Scheduler.Cancel(unit.March);
            unit.March = leg;
        }
        // The log of a messenger setting out leaves out what they saw; the pending delivery has it all.
        foreach (var ride in restored.OfType<MessengerArrivesEvent>())
            if (_state.Entities.Get<Messenger>(ride.MessengerId) is { } rider) rider.Payload = ride.Message;
        foreach (var work in restored.OfType<AgentWorksEvent>())
        {
            if (_state.Entities.Get<Agent>(work.TargetEntityId) is not { } agent) continue;
            agent.NextWork = work;
            AskCounsel(agent);
        }
        await WakeNpcsAsync(restored);
        await PersistChangesAsync();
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
            if (_state.Deposed.ContainsKey(kingId))
                return $"The name of {kingId} still belongs to a ruler who was overthrown. Choose another.";
            if (_state.Entities.Get(kingId) != null || FindKing(kingId) != null)
                return $"There is already a ruler called {kingId}. Choose another name.";

            var homeland = PickFreeTuath();
            if (homeland == null)
                return "Every kingdom on the map is already ruled. Ask an admin to start a new game.";

            var seat = Map.SeatOf(homeland);
            var king = new King(kingId, homeland.Name, seat, slackUserId);
            _state.Entities.Register(king);
            ClaimHomeland(king);
            _state.Silver.Set(king.FactionId, Treasuries.Opening, _state.Clock.Now);
            await LogEntityRegisteredAsync(king);
            await AnnounceArrivalAsync(king);
            await ActedAsync(king);
            var lords = await GrantHoldingsAsync(king);
            await PersistChangesAsync();

            return $"You are now *{kingId}* of *{homeland.Name}* in {homeland.Province.Name}, seated at {seat.Name}.\n" +
                   "Everything you send me here is private. Other rulers only hear from you through messengers.\n" +
                   (lords.Count == 0 ? "" : $"Holding land for you: {string.Join(", ", lords.Select(l => $"{l.Id} at {l.Holding.Name}"))}. " +
                       "They have minds of their own. Write to them with *send [name]: [message]*, and don't leave them without word for long.\n") +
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

            // Only the king's own people are looked up, so a rival's units aren't given away.
            var recipient = FindUnitOf(king, recipientName);
            if (recipient == null)
                return FindKing(recipientName) != null
                    ? "Rulers don't take orders. Use *send [ruler]: [message]* to send them a messenger."
                    : $"Nobody called '{recipientName}' serves you.";

            // The king can only go by the last report, so every estimate here does too.
            var believedAt = LastKnownRegion(king, recipient);

            var (inquiry, unknown) = ReadReportOn(king, recipient, content);
            if (unknown != null) return unknown;
            if (inquiry != null && recipient is Npc)
            {
                var ride = await SendMessengerAsync(king, recipient, believedAt, inquiry);
                return $"The messenger should reach {recipient.Id} at {believedAt.Name} in {ride:F1} game-days. Their answer will only be as good as their judgment, and their honesty.";
            }

            if (recipient is Agent agent) return await DispatchAgentOrderAsync(king, agent, believedAt, content);

            // Check a march order now, so a misspelt place fails here rather than silently in the field,
            // and write the place's full name into the order.
            string? marchNote = null;
            if (ComeToCourt.IsMatch(content.Trim())) content = MoveOrderTrigger.Prefix +
                (recipient is Lord vassal && GoHome.IsMatch(content.Trim()) ? vassal.Holding : king.Location).Name;
            if (content.StartsWith(MoveOrderTrigger.Prefix, StringComparison.OrdinalIgnoreCase))
            {
                var place = content[MoveOrderTrigger.Prefix.Length..].Trim();
                var lookup = _state.Map.ResolveRegion(place);
                if (lookup.Region == null) return Map.DescribeFailure(place, lookup);

                var route = _state.Map.ShortestPath(believedAt, lookup.Region);
                if (route == null) return $"There's no way from {believedAt.Name} to {lookup.Region.Name}.";

                content = MoveOrderTrigger.Prefix + lookup.Region.Name;
                marchNote = route.Days == 0
                    ? $" {recipient.Id} was already at {lookup.Region.Name} by the last report."
                    : $" From there, the march to {lookup.Region.Name} takes about {route.Days:F1} game-days.";
            }

            var warning = "";
            if (marchNote == null)
            {
                var (blockade, error) = BlockadeOrder.Read(_state, king.FactionId, content);
                if (error != null) return error;
                if (blockade != null)
                {
                    if (recipient is Lord) return "Lords don't hold the roads for you. Order a general to do that.";
                    if (blockade.Place != null && _state.Map.ShortestPath(believedAt, blockade.Place) == null)
                        return $"There's no way from {believedAt.Name} to {blockade.Place.Name}.";
                    content = blockade.Describe();
                    warning = $"\nOrder: *{content}*." + (blockade.Lift ? "" : AggressionWarning);
                }
            }

            var days = await SendMessengerAsync(king, recipient, believedAt, content);
            return $"Order dispatched. The messenger should reach {believedAt.Name}, where {recipient.Id} was last reported, " +
                   $"in {days:F1} game-days, and will follow if {recipient.Id} has moved on.{marchNote}{warning}";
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
            if (recipient == null && FindUnitOf(king, recipientName) is Npc servant)
            {
                var seenAt = LastKnownRegion(king, servant);
                var ride = await SendMessengerAsync(king, servant, seenAt, content, Purpose.Letter);
                return $"Your messenger rides for {servant.Id}, last reported at {seenAt.Name}, and should arrive in {ride:F1} game-days.";
            }
            if (recipient == null)
                return $"No ruler called '{recipientName}', and nobody of that name serves you. Type *show rulers* to see who is playing, or *show court* for your own people.";
            if (recipient == king) return "You can't send a messenger to yourself.";

            var days = await SendMessengerAsync(king, recipient, recipient.Location, content, Purpose.Letter);
            return $"Your messenger rides for {recipient.Id} of {recipient.FactionId}, and should arrive in {days:F1} game-days.";
        }
        finally { _gate.Release(); }
    }

    private const string NotJoined = "You don't rule a kingdom yet. Type *join [name]* to claim one.";

    private async Task<double> SendMessengerAsync(King king, Entity recipient, Region believedAt, string content,
        Purpose purpose = Purpose.None, double silver = 0)
    {
        await ActedAsync(king);
        var days = Courier.Send(_state, king, recipient, believedAt, content, purpose: purpose, silver: silver);
        await PersistChangesAsync();
        return days;
    }

    private Region LastKnownRegion(King king, Entity unit) =>
        _state.Intel.LastKnown(king.FactionId, unit.Id) is { } s && _state.Map.GetRegion(s.RegionName) is { } region
            ? region
            : king.Location;

    // Exact id first ("General Aodh"), then the bare name ("Aodh").
    private Entity? FindUnitOf(King king, string name)
    {
        name = name.Trim();
        var units = _state.Entities.All().Where(e => e is not Messenger and not King && e.FactionId == king.FactionId).ToList();
        return units.FirstOrDefault(e => e.Id.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? units.FirstOrDefault(e => e.Id.Split(' ', 2) is [_, var bare] && bare.Equals(name, StringComparison.OrdinalIgnoreCase));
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
            // Read lazily: handling one event may schedule another that is already due, and after
            // downtime they have to play out in time order.
            foreach (var gameEvent in _state.Scheduler.GetDueEvents(_state.Clock.RealNow))
                await ProcessEventAsync(gameEvent);
        }
        finally { _gate.Release(); }
    }

    // Commands that only look at the game use this, so they never read it halfway through a change.
    public async Task<T> ReadAsync<T>(Func<T> read)
    {
        await _gate.WaitAsync();
        try { return read(); }
        finally { _gate.Release(); }
    }

    private async Task ProcessEventAsync(GameEvent gameEvent)
    {
        await _eventStore.RemovePendingAsync(gameEvent.Id);

        _state.Clock.EnterEvent(gameEvent.ScheduledTime);
        try
        {
            switch (gameEvent)
            {
                case MessengerArrivesEvent e:
                    await HandleMessengerArrivesAsync(e);
                    break;
                case EntityArrivesEvent e:
                    await HandleEntityArrivesAsync(e);
                    break;
                case MessengerPassesEvent e:
                    await HandleMessengerPassesAsync(e);
                    break;
                case AgentWorksEvent e:
                    await HandleAgentWorksAsync(e);
                    break;
                case NpcThinksEvent e:
                    await HandleNpcThinksAsync(e);
                    break;
                case NpcRepliesEvent e:
                    await HandleNpcRepliesAsync(e);
                    break;
                case RebellionEvent e:
                    await HandleRebellionAsync(e);
                    break;
                case AgentLostNewsEvent e:
                    await HandleAgentLostNewsAsync(e);
                    break;
            }
        }
        finally { _state.Clock.LeaveEvent(); }
    }

    private async Task HandleMessengerArrivesAsync(MessengerArrivesEvent e)
    {
        var messenger = _state.Entities.Get<Messenger>(e.MessengerId);
        if (messenger == null || !messenger.IsAlive) return;

        var recipient = _state.Addressee(e.TargetEntityId);
        if (recipient == null || recipient is Agent { State.Caught: true }) return;

        // Not where they were said to be: ask around and ride after them.
        if (e.RegionName != null && _state.Map.GetRegion(e.RegionName) is { } reached && reached != recipient.Location)
        {
            messenger.Location = reached;
            var days = _state.Map.ShortestTravelTime(reached, recipient.Location) ?? 1.0;
            _state.Scheduler.Schedule(new MessengerArrivesEvent(
                recipient.Id, messenger.Id, e.Message, _state.Clock.After(days), regionName: recipient.Location.Name));
            Courier.RideOn(_state, messenger.Id, reached, recipient.Location);
            await PersistChangesAsync();
            return;
        }

        messenger.Location = recipient.Location;
        await LogAsync("MessengerArrived", new { e.MessengerId, RecipientId = recipient.Id });

        // Fire triggers — triggers may schedule new events via state.Scheduler
        // We intercept scheduler additions to also persist them
        var wasStanding = recipient.March == null;
        if (recipient is Npc npc) await HearAsync(npc, e.Message);
        // Rebels no longer take orders, and a letter is not an order.
        if (e.Message.Purpose == Purpose.None && recipient is not Npc { Mind.Stage: PlotStage.Risen }
            && !(recipient is Npc asked && AnswerInquiry(asked, e.Message)))
        {
            recipient.HandleEvent(e, _state);
            if (recipient is Agent agent) await ObeyAsync(agent, e.Message);
            else await ObeyBlockadeOrderAsync(recipient, e.Message);
        }
        await PersistChangesAsync();

        if (wasStanding && recipient.March != null)
            await WitnessAsync(recipient, "has set out from");

        if (recipient is King king)
        {
            if (e.Message.Report != null)
                await LearnAsync(king.FactionId, e.Message.Report);

            if (e.Message.Silver > 0) await SettleSilverAsync(king.FactionId, e.Message.Silver);

            var sender = _state.Entities.Get(e.Message.SenderId);
            var from = sender is King sk ? $"{sk.Id} of {sk.FactionId}" : sender is Messenger ? "your own messenger, turned back on the road" : e.Message.SenderId;
            var age = _state.Clock.DaysBetween(e.Message.SentAt, _state.Clock.Now);
            var sent = age >= 0.05 ? $", sent {age:0.#} game-days ago" : "";
            var tampered = messenger.TamperedAt == null ? ""
                : $"\n:warning: _The messenger thinks someone went through their satchel at {messenger.TamperedAt}._";
            if (messenger.ChasedBy != null) tampered += $"\n:crossed_swords: _The messenger got away from {messenger.ChasedBy}, who tried to stop them by force._";
            if (e.Message.Silver > 0) tampered += $"\n:moneybag: They bring you {e.Message.Silver:0.#} oz of silver.";
            var replyHint = sender is King || (sender is Npc && e.Message.Purpose != Purpose.None) ? $"\n_Reply with: send {sender.Id}: [your message]_" : "";
            await NotifyAsync(king, $":scroll: A messenger arrives from *{from}*{sent}:\n>{e.Message.Content.Replace("\n", "\n>")}{tampered}{replyHint}");
        }
    }

    private async Task HandleEntityArrivesAsync(EntityArrivesEvent e)
    {
        var unit = _state.Entities.Get(e.TargetEntityId);
        var region = _state.Map.GetRegion(e.DestinationRegionName);
        if (unit == null || region == null) return;

        unit.Location = region;
        unit.March = null;
        await LogAsync("EntityArrived", new { EntityId = unit.Id, e.DestinationRegionName, SeenAt = _state.Clock.Now });

        if (!e.IsLastLeg && _state.Map.GetRegion(e.FinalDestinationName!) is { } final)
            March.ScheduleNextLeg(_state, unit, final);

        unit.HandleEvent(e, _state);
        if (unit is Npc npc && unit.March == null) await ReachedAsync(npc);

        // The king hears nothing until a messenger gets home. Units write when they finish a march,
        // when they run into a rival, and when they pass the king's own seat.
        var company = FieldReport.Company(_state, unit);
        if (unit is Npc { Mind.Stage: PlotStage.Risen })
        {
            // Rebels don't report to the king they have come to depose, but the king can see their camp.
            if (_state.KingOf(unit.FactionId) is { } besieged && besieged.Location == region)
                await LearnAsync(besieged.FactionId, [FieldReport.See(_state, unit, besieged)]);
        }
        else if (unit.March == null)
            FieldReport.Send(_state, unit, $"I have arrived at {region.Name}. {LandNote(unit, region)}" +
                (unit.Blockade is { } b && b.RegionName == region.Name ? $" We will stop {Whose(b)} messengers here." : ""));
        else if (company.Any(o => o.FactionId != unit.FactionId || o is King))
            FieldReport.Send(_state, unit, $"I am passing through {region.Name} on the way to {unit.March.FinalDestinationName}.");
        if (unit is Agent agent && unit.March == null) await SettleInAsync(agent);
        await PersistChangesAsync();

        await WitnessAsync(unit, unit.March == null ? "has arrived at" : "is passing through");
    }

    private string LandNote(Entity unit, Region region) =>
        region.OwnedByFactionId is not { } owner ? "Nobody rules this land."
        : owner == unit.FactionId ? "This land is yours."
        : $"This land belongs to {_state.KingOf(owner)?.Id ?? owner}.";

    // ── Intelligence ─────────────────────────────────────────────────────────

    // Rivals in the same place notice a unit coming or going. Each faction there sends word once:
    // a ruler on the spot sees it with their own eyes, otherwise one of their units writes home.
    private async Task WitnessAsync(Entity subject, string did)
    {
        if (subject.IsCovert) return;

        var observers = FieldReport.Company(_state, subject)
            .Concat(_state.Entities.AllOf<Agent>().Where(a => a.IsSpy && a.Location == subject.Location && IsEmbedded(a)))
            .Where(o => o.FactionId != subject.FactionId)
            .GroupBy(o => o.FactionId)
            .Select(g => g.First()); // kings sort first, then generals, armies, filid and spies

        foreach (var observer in observers)
        {
            var news = $"{FieldReport.Describe(subject)} {did} {subject.Location.Name}.";
            if (observer is King king)
            {
                await LearnAsync(king.FactionId, [FieldReport.See(_state, subject, king)]);
                await NotifyAsync(king, $":eyes: From your seat you see that {news}");
            }
            else FieldReport.Send(_state, observer, news, about: subject);
        }
        await PersistChangesAsync();
    }

    // Someone new appears on the map: they are noticed, and a new king takes in who is already there.
    private async Task AnnounceArrivalAsync(Entity newcomer)
    {
        await WitnessAsync(newcomer, "has appeared at");
        if (newcomer is not King king) return;

        var strangers = FieldReport.Company(_state, king);
        if (strangers.Count == 0) return;
        await LearnAsync(king.FactionId, strangers.Select(s => FieldReport.See(_state, s, king)).ToList());
        await NotifyAsync(king, $":eyes: From your seat you see {string.Join("; ", strangers.Select(FieldReport.Describe))}.");
    }

    // Adds to what a ruler knows, and logs it so it survives a restart.
    private async Task LearnAsync(string factionId, IReadOnlyList<Sighting> sightings)
    {
        _state.Intel.Record(factionId, sightings);
        await LogAsync("IntelGained", new IntelGainedPayload(factionId, sightings));
    }

    // Rulers know where their people are when they enter service, since that happens in person.
    private void RecordFirstPosition(Entity entity, DateTime when)
    {
        if (entity is Messenger) return;
        _state.Intel.Record(entity.FactionId, [new Sighting(entity.Id, entity.Type, entity.FactionId,
            entity.Location.Name, when, Size: entity is Army a ? a.Size : 0)]);
    }

    // Notifications go only to the king's own private DM, never to a channel.
    private async Task NotifyAsync(King king, string message)
    {
        if (!king.IsPlayer) return;
        await _notifier.NotifyAsync(king.SlackUserId, message);
    }

    // Handling an event can spawn messengers and schedule or cancel events in memory.
    // Write all of that to the store.
    private async Task PersistChangesAsync()
    {
        foreach (var entity in _state.Entities.TakeSpawned())
        {
            await LogEntityRegisteredAsync(entity);
            if (entity is Messenger { Payload: var m } && _state.Entities.Get(m.SenderId) is Npc writer)
                await RememberAsync(writer, $"I wrote to {m.RecipientId}{(m.Silver > 0 ? $", with {m.Silver:0.#} oz of silver" : "")}: \"{Excerpt(m.Content)}\"", m.RecipientId);
        }
        foreach (var pending in _state.Scheduler.UnpersistedEvents())
            await _eventStore.SavePendingAsync(ToPendingEvent(pending));
        foreach (var cancelled in _state.Scheduler.CancelledEvents())
            await _eventStore.RemovePendingAsync(cancelled.Id);
    }

    // The log is ordered by OccurredAt, so it uses the real time of writing, not the event's time.
    private Task LogAsync(string eventType, object payload) =>
        _eventStore.AppendFiredAsync(new PersistedEvent
        {
            OccurredAt = _state.Clock.RealNow,
            EventType = eventType,
            Payload = JsonSerializer.Serialize(payload)
        });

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
                    "General"   => new General(r.Id, r.FactionId, location, r.Sheet),
                    "Lord"      => new Lord(r.Id, r.FactionId, location, r.Sheet!),
                    "Army"      => new Army(r.Id, r.FactionId, location, r.Size),
                    "Messenger" => new Messenger(r.Id, r.FactionId, location,
                                      new Message(r.MessageSenderId!, r.MessageRecipientId!,
                                          r.MessageContent!, r.MessageSentAt!.Value, r.MessageId),
                                      r.DestinationEntityId!),
                    "Envoy"     => new Agent(r.Id, EntityType.Envoy, r.FactionId, location, r.Sheet!),
                    "Spy"       => new Agent(r.Id, EntityType.Spy, r.FactionId, location, r.Sheet!),
                    _ => throw new InvalidOperationException($"Unknown entity type: {r.EntityType}")
                };
                _state.Entities.Register(entity);
                RecordFirstPosition(entity, stored.OccurredAt);
                if (entity is Lord) _hasHadLords.Add(entity.FactionId);
                if (entity is King replayedKing)
                {
                    ClaimHomeland(replayedKing);
                    _state.Silver.Set(replayedKing.FactionId, Treasuries.Opening, stored.OccurredAt);
                }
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
                {
                    entity.Location = dest;
                    // Before reports travelled by messenger, the king was told of arrivals at once.
                    if (r.SeenAt == null) RecordFirstPosition(entity, stored.OccurredAt);
                }
                break;
            }
            case "IntelGained":
            {
                var r = JsonSerializer.Deserialize<IntelGainedPayload>(stored.Payload, JsonOptions)!;
                _state.Intel.Record(r.FactionId, r.Sightings);
                break;
            }
            case "MessageCopied":
            {
                var r = JsonSerializer.Deserialize<MessageCopiedPayload>(stored.Payload, JsonOptions)!;
                if (_state.Entities.Get<Messenger>(r.MessengerId) is { } m) RecordCopy(m, r);
                break;
            }
            case "AgentChanged":
            {
                var r = JsonSerializer.Deserialize<AgentChangedPayload>(stored.Payload, JsonOptions)!;
                if (_state.Entities.Get<Agent>(r.AgentId) is { } agent) agent.State = r.State;
                break;
            }
            case "AgentGone":
            {
                var r = JsonSerializer.Deserialize<AgentGonePayload>(stored.Payload, JsonOptions)!;
                if (_state.Entities.Get<Agent>(r.AgentId) is { } agent) Forget(agent);
                break;
            }
            case "SilverSettled":
            {
                var r = JsonSerializer.Deserialize<SilverSettledPayload>(stored.Payload, JsonOptions)!;
                _state.Silver.Set(r.FactionId, r.Balance, r.AsOf);
                break;
            }
            case "BlockadeChanged":
            {
                var r = JsonSerializer.Deserialize<BlockadeChangedPayload>(stored.Payload, JsonOptions)!;
                if (_state.Entities.Get(r.UnitId) is { } unit) unit.Blockade = r.Blockade;
                break;
            }
            case "MessengerChased":
            {
                var r = JsonSerializer.Deserialize<MessengerChasedPayload>(stored.Payload, JsonOptions)!;
                if (_state.Entities.Get<Messenger>(r.MessengerId) is { } chased) chased.ChasedBy = r.By;
                break;
            }
            case "NpcChanged":
            {
                var r = JsonSerializer.Deserialize<NpcChangedPayload>(stored.Payload, JsonOptions)!;
                if (_state.Entities.Get<Npc>(r.Id) is { } npc) npc.Mind = r.State;
                break;
            }
            case "NpcRemembers":
            {
                var r = JsonSerializer.Deserialize<NpcRemembersPayload>(stored.Payload, JsonOptions)!;
                _state.Entities.Get<Npc>(r.Id)?.Record.Add(r.Memory);
                break;
            }
            case "NpcGone":
            {
                var r = JsonSerializer.Deserialize<NpcGonePayload>(stored.Payload, JsonOptions)!;
                if (_state.Entities.Get<Npc>(r.Id) is { } npc) ForgetNpc(npc);
                break;
            }
            case "KingActed":
            {
                var r = JsonSerializer.Deserialize<KingActedPayload>(stored.Payload, JsonOptions)!;
                if (_state.Entities.Get<King>(r.Id) is { } king) king.LastActed = r.When;
                break;
            }
            case "KingOverthrown":
            {
                var r = JsonSerializer.Deserialize<KingOverthrownPayload>(stored.Payload, JsonOptions)!;
                Crown(r, stored.OccurredAt);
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

        var general = new General(entityId, king.FactionId, king.Location,
            CharacterSheet.Roll(EntityType.General, _state.Map.AllProvinces.ToList(), _dice));
        _state.Entities.Register(general);
        await LogEntityRegisteredAsync(general);
        await AnnounceArrivalAsync(general);
        await ActedAsync(king);
        await BeginLifeAsync(general, $"I entered the service of {king.Id} as a general.");
        await PersistChangesAsync();

        return $"*{entityId}* has joined your cause at {king.Location.Name}.\n{general.Sheet.Background}\nThey strike you as: {await TakeMeasureAsync(king, general)}";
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
                g.Id, "General", g.FactionId, g.Location.Name, Sheet: g.Sheet)),
            Lord l => JsonSerializer.Serialize(new EntityRegisteredPayload(
                l.Id, "Lord", l.FactionId, l.Holding.Name, Sheet: l.Sheet)),
            Army a => JsonSerializer.Serialize(new EntityRegisteredPayload(
                a.Id, "Army", a.FactionId, a.Location.Name, Size: a.Size)),
            Agent a => JsonSerializer.Serialize(new EntityRegisteredPayload(
                a.Id, a.Type.ToString(), a.FactionId, a.Location.Name, Sheet: a.Sheet)),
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
            OccurredAt = _state.Clock.RealNow,
            EventType = "EntityRegistered",
            Payload = payload
        });
        RecordFirstPosition(entity, _state.Clock.Now);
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
        DateTime? MessageSentAt = null, string? DestinationEntityId = null,
        CharacterSheet? Sheet = null);

    private record MessengerArrivedPayload(string MessengerId, string RecipientId);
    private record EntityArrivedPayload(string EntityId, string DestinationRegionName, DateTime? SeenAt = null);
    private record IntelGainedPayload(string FactionId, IReadOnlyList<Sighting> Sightings);
    private record MessengerKilledPayload(string MessengerId);
}
