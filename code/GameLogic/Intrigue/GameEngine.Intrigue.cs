using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SlackStrategyGame.GameLogic;

// Envoys and spies: hiring, orders, what they learn each day at a rival's court, and getting caught.
public partial class GameEngine
{
    private readonly IAgentMind? _mind;
    private readonly Random _dice;

    // The AI's view of each agent's next day. Asked for a day ahead so the game never waits on it.
    private readonly Dictionary<string, Task<AgentCounsel?>> _counsel = new();

    // A letter counts as news at court for this many game-days.
    private const double LetterDays = 5;
    private const int MemorySize = 100;

    // ── Commands ─────────────────────────────────────────────────────────────

    public async Task<string> RecruitAgentAsync(string slackUserId, EntityType type, string name)
    {
        await _gate.WaitAsync();
        try
        {
            var king = FindKingForUser(slackUserId);
            if (king == null) return NotJoined;

            var title = Agent.Title(type);
            name = Regex.Replace(name, @"\s+", " ").Trim();
            if (!RulerName.IsMatch(name))
                return $"Give them a name of letters, spaces, hyphens or apostrophes, at most 24 characters: recruit {title.ToLowerInvariant()} [name]";

            var id = $"{title} {name}";
            if (_state.Entities.All().Any(e => e.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
                return $"Someone called {id} is already known in Ireland. Choose another name.";

            var cost = Agent.HireCost(type);
            var silver = _state.Silver.Balance(king.FactionId);
            if (silver < cost)
                return $"Hiring a {title.ToLowerInvariant()} costs {cost:0} oz of silver and you have {silver:0.#} oz. See *show silver*.";

            var sheet = CharacterSheet.Roll(type, _state.Map.AllProvinces.ToList(), _dice);
            var agent = new Agent(id, type, king.FactionId, king.Location, sheet);
            await SettleSilverAsync(king.FactionId, -cost);
            _state.Entities.Register(agent);
            await LogEntityRegisteredAsync(agent);
            await SetStateAsync(agent, agent.State with { PayPerDay = Agent.Pay(type, Stance.Home) });
            await AnnounceArrivalAsync(agent);
            await ActedAsync(king);
            await BeginLifeAsync(agent, $"I entered the service of {king.Id}.");
            await PersistChangesAsync();

            return $"*{id}* enters your service at {king.Location.Name} for {cost:0} oz of silver, and {agent.State.PayPerDay:0} oz a game-day while at home.\n" +
                   $"{sheet.Background}\nThey strike you as: {await TakeMeasureAsync(king, agent)}\n" +
                   (type == EntityType.Spy
                       ? $"At home they root out enemy spies. To embed them at a rival's seat: *order {id} to go to [ruler] and spy*"
                       : $"To send them out: *order {id} to go to [ruler] and listen*");
        }
        finally { _gate.Release(); }
    }

    public async Task<string> DismissAgentAsync(string slackUserId, string name)
    {
        await _gate.WaitAsync();
        try
        {
            var king = FindKingForUser(slackUserId);
            if (king == null) return NotJoined;
            if (FindUnitOf(king, name) is not Agent agent) return $"No fili or spy called '{name}' serves you.";

            // Compare both what the ruler knows and what is true, and say the same thing either way.
            if (LastKnownRegion(king, agent) != king.Location || agent.Location != king.Location || agent.March != null)
                return $"You can only dismiss {agent.Id} in person. *order {agent.Id} to come home* first.";

            await SettleSilverAsync(king.FactionId);
            await ActedAsync(king);
            await RemoveAgentAsync(agent);
            return $"{agent.Id} leaves your service.";
        }
        finally { _gate.Release(); }
    }

    // A ruler sends another ruler's fili away from their own seat.
    public async Task<string> ExpelAsync(string slackUserId, string name)
    {
        await _gate.WaitAsync();
        try
        {
            var king = FindKingForUser(slackUserId);
            if (king == null) return NotJoined;

            name = name.Trim();
            var fili = FieldReport.Company(_state, king).OfType<Agent>()
                .Where(a => a.FactionId != king.FactionId && a.March == null)
                .FirstOrDefault(a => a.Id.Equals(name, StringComparison.OrdinalIgnoreCase)
                    || a.Id.Split(' ', 2)[1].Equals(name, StringComparison.OrdinalIgnoreCase));
            if (fili == null) return $"No visiting fili called '{name}' is at your seat.";

            await ActedAsync(king);
            await SendAwayAsync(fili, king);
            await PersistChangesAsync();
            return $"{fili.Id} of {fili.FactionId} is sent from your hall, and won't be received again.";
        }
        finally { _gate.Release(); }
    }

    private async Task<string> DispatchAgentOrderAsync(King king, Agent agent, Region believedAt, string content)
    {
        if (content.Length > 500) return "Keep orders to an envoy or spy under 500 characters.";
        var (order, error) = AgentOrder.Read(_state, agent, content, agent.State.OrderedTo, agent.State.OrderedStance);
        if (order == null) return error!;

        var ride = "";
        if (!order.ReportOnly)
        {
            // They were told in person when they got home.
            if (order.Host != null && agent.Location == king.Location && agent.State.BarredFrom?.Contains(order.Host.FactionId) == true)
                return $"{order.Host.Id} has sworn never to receive {agent.Id} again. Send someone else.";

            var pay = Agent.Pay(agent.Type, order.Stance);
            await SettleSilverAsync(king.FactionId);
            await SetStateAsync(agent, agent.State with { PayPerDay = pay, OrderedTo = order.Host?.FactionId, OrderedPlace = order.Place?.Name, OrderedStance = order.Stance });
            ride = $"\nOrder: *{order.Describe()}*. Pay: {pay:0} oz of silver a game-day from now on " +
                   $"(income {_state.Silver.Income(king.FactionId):0.#}, all wages {_state.Silver.Wages(king.FactionId):0.#}).";
        }

        var days = await SendMessengerAsync(king, agent, believedAt, content);
        return $"Order dispatched. The messenger should reach {believedAt.Name}, where {agent.Id} was last reported, in {days:F1} game-days.{ride}";
    }

    // ── Orders arriving and journeys ending ──────────────────────────────────

    private async Task ObeyAsync(Agent agent, Message message)
    {
        if (_state.Entities.Get(message.SenderId) is not King king || king.FactionId != agent.FactionId) return;
        var (order, _) = AgentOrder.Read(_state, agent, message.Content, agent.State.PostedTo, agent.State.Stance);
        if (order == null) return;

        if (order.ReportOnly)
        {
            FieldReport.Send(_state, agent, agent.March is { } leg
                ? $"I am on the road from {agent.Location.Name} to {leg.FinalDestinationName ?? leg.DestinationRegionName}."
                : $"I am at {agent.Location.Name}. My orders: {(agent.State.PostedPlace is { } place ? new AgentOrder(false, null, Stance.Embedded, _state.Map.GetRegion(place)).Describe() : agent.State.PostedTo is { } at && _state.KingOf(at) is { } h ? new AgentOrder(false, h, agent.State.Stance).Describe() : "stay at home")}.");
            return;
        }

        if (order.Host != null && agent.State.BarredFrom?.Contains(order.Host.FactionId) == true)
        {
            FieldReport.Send(_state, agent, $"{order.Host.Id} has sworn never to receive me again, so I cannot do as you ask.");
            return;
        }

        // The new orders reached them on the way home from a court that sent them away.
        var excuse = agent.State.Expelled ? $"I was sent away in disgrace. I will not be received again by {BarredCourts(agent)}. " : "";
        await SetStateAsync(agent, agent.State with
        {
            Stance = order.Stance, PostedTo = order.Host?.FactionId, PostedPlace = order.Place?.Name, Suspicion = (order.Host ?? king).Location == agent.Location ? agent.State.Suspicion : 0, Instructions = message.Content, Expelled = false
        });

        var destination = order.Place ?? (order.Host ?? king).Location;
        if (agent.Location == destination && agent.March == null)
        {
            await SettleInAsync(agent);
            FieldReport.Send(_state, agent, $"{excuse}I have your new orders: {(order.Host == null && order.Place == null ? "stay at home" : order.Describe())}.");
            return;
        }
        StopWork(agent);
        var days = March.Begin(_state, agent, destination);
        FieldReport.Send(_state, agent, $"{excuse}I am setting out for {destination.Name}, arriving in {days:F1} game-days.");
    }

    // They have reached the end of a journey, or been given new orders where they already are.
    private async Task SettleInAsync(Agent agent)
    {
        if (agent.State.PostedTo != null || agent.State.PostedPlace != null)
        {
            if (PostOf(agent) != agent.Location) return;
            if (agent.NextWork == null) ScheduleWork(agent);
            else AskCounsel(agent);
            return;
        }

        StopWork(agent);
        if (!agent.State.Expelled || _state.KingOf(agent.FactionId) is not { } king || king.Location != agent.Location) return;

        await SettleSilverAsync(agent.FactionId);
        await SetStateAsync(agent, agent.State with { Expelled = false, PayPerDay = Agent.Pay(agent.Type, Stance.Home), OrderedTo = null, OrderedPlace = null, OrderedStance = Stance.Home });
        Courier.Send(_state, agent, king, king.Location, $"I was sent away in disgrace. I will not be received again by {BarredCourts(agent)}.");
    }

    private string BarredCourts(Agent agent) =>
        string.Join(" or ", (agent.State.BarredFrom ?? []).Select(f => _state.KingOf(f)?.Id ?? f));

    // Where they are meant to be working, or null if that is at home.
    private Region? PostOf(Agent agent) =>
        agent.State.PostedPlace is { } place ? _state.Map.GetRegion(place)
        : agent.State.PostedTo is { } court ? _state.KingOf(court)?.Location : null;

    private void ScheduleWork(Agent agent)
    {
        agent.NextWork = new AgentWorksEvent(agent.Id, _state.Clock.After(1));
        _state.Scheduler.Schedule(agent.NextWork);
        AskCounsel(agent);
    }

    private void StopWork(Agent agent)
    {
        if (agent.NextWork != null) _state.Scheduler.Cancel(agent.NextWork);
        agent.NextWork = null;
        _counsel.Remove(agent.Id);
    }

    private void AskCounsel(Agent agent)
    {
        _counsel.Remove(agent.Id);
        if (_mind == null || agent.State.PostedTo is not { } posting) return;
        if (_state.KingOf(posting) is not { } host || _state.KingOf(agent.FactionId) is not { } king) return;
        if (_state.Silver.Balance(agent.FactionId) <= 0) return;

        var brief = new AgentBrief(agent.Id, agent.IsSpy, agent.Sheet, agent.State.Stance, agent.State.Instructions,
            king.Id, host.Id, host.FactionId, host.Location.ParentTuath?.Province.Name ?? "");
        var neededBy = agent.NextWork!.ScheduledTime;
        _counsel[agent.Id] = Task.Run(() => _mind.ConsiderAsync(brief, neededBy));
    }

    // ── A day at court ───────────────────────────────────────────────────────

    private async Task HandleAgentWorksAsync(AgentWorksEvent e)
    {
        if (_state.Entities.Get<Agent>(e.TargetEntityId) is not { State.Caught: false } agent || agent.NextWork?.Id != e.Id) return;
        agent.NextWork = null;
        if (_state.KingOf(agent.FactionId) is not { } king || agent.March != null || PostOf(agent) != agent.Location) return;
        // The ruler with a reason to catch them: at a court its king, elsewhere whoever holds the land.
        var host = agent.State.PostedTo is { } court ? _state.KingOf(court)
            : agent.Location.OwnedByFactionId is { } owner && owner != agent.FactionId ? _state.KingOf(owner) : null;

        _counsel.Remove(agent.Id, out var asked);
        var counsel = asked is { IsCompletedSuccessfully: true } ? asked.Result : null;

        if (_state.Silver.Balance(agent.FactionId) <= 0)
        {
            if (!agent.State.Unpaid)
            {
                await SetStateAsync(agent, agent.State with { Unpaid = true });
                Courier.Send(_state, agent, king, king.Location, "My silver has run out, and tongues here don't loosen for nothing. I can do no more until you can pay me.");
            }
        }
        else
        {
            if (agent.State.Unpaid) await SetStateAsync(agent, agent.State with { Unpaid = false });
            if (host != null && await IsCaughtAsync(agent, host, counsel))
            {
                await PersistChangesAsync();
                return;
            }
            if (host != null && agent.State.PostedTo != null) await GatherAsync(agent, king, host, counsel);
        }

        ScheduleWork(agent);
        await PersistChangesAsync();
    }

    // Percent chance of being caught in a day, before anyone is looking for them.
    private static double Exposure(Agent agent) => (agent.IsSpy, agent.State.Stance) switch
    {
        (_, Stance.Courtly) => 0,
        (true, Stance.Listen) => 2,
        (true, Stance.Embedded) => 3,
        (true, Stance.Probe) => 4,
        (true, _) => 6,
        (false, Stance.Listen) => 2,
        (false, Stance.Probe) => 5,
        _ => 8
    };

    private List<Agent> GuardsOf(King host) => _state.Silver.Balance(host.FactionId) <= 0 ? [] :
        _state.Entities.AllOf<Agent>()
            .Where(a => a.IsSpy && a.FactionId == host.FactionId && a.State.PostedTo == null
                && a.Location == host.Location && a.March == null && !a.State.Caught)
            .OrderByDescending(a => HuntingSkill(a))
            .ToList();

    // Working out who doesn't belong takes a sharp mind most of all, then friends who will talk and an
    // understanding of how liars work. Percent a day.
    private static double HuntingSkill(Agent hunter) =>
        (hunter.Sheet.Intelligence * 2 + hunter.Sheet.Charisma + hunter.Sheet.Guile) * 0.3;

    private async Task<bool> IsCaughtAsync(Agent agent, King host, AgentCounsel? counsel)
    {
        var risk = Exposure(agent);
        if (risk == 0) return false;

        var guards = agent.Location == host.Location ? GuardsOf(host) : [];
        // Each spy hunter adds about 6%, and a sharp general at the seat a little. It is harder to pick
        // out someone who only listens. Once a hunter has the scent, every day gets more dangerous.
        var watch = guards.Sum(HuntingSkill)
            + _state.Entities.AllOf<General>().Where(g => g.FactionId == host.FactionId && g.Location == agent.Location && g.March == null)
                .Sum(g => g.Sheet.Intelligence * 0.2);
        if (agent.State.Stance == Stance.Listen) watch /= 2;
        // Charm helps an agent pass for a harmless guest, and guile helps them lie when asked.
        var cover = (agent.Sheet.Guile - 5) * 1.5 + (agent.Sheet.Charisma - 5) * 0.75 + (counsel?.Discretion ?? 0) * 3;
        var chance = Math.Clamp(risk + watch + agent.State.Suspicion - cover, 1, 75);

        var roll = _dice.NextDouble() * 100;
        var guard = guards.FirstOrDefault();
        if (roll >= chance)
        {
            if (guard != null && roll < chance + 8)
            {
                await SetStateAsync(agent, agent.State with { Suspicion = agent.State.Suspicion + guard.Sheet.Intelligence });
                await NotifyAsync(host, $":mag: {guard.Id} tells you: _someone at your seat is asking questions they shouldn't. I haven't found out who, but I am getting closer._");
            }
            return false;
        }

        var catcher = guard == null ? "Your household" : guard.Id;
        if (!agent.IsSpy)
        {
            await NotifyAsync(host, $":no_entry: {catcher} caught *{agent.Id}* of {agent.FactionId} prying into your affairs. " +
                "A poet can't be harmed without disgrace, so they are sent home and won't be received again.");
            await SendAwayAsync(agent, host);
            return true;
        }

        var named = 1 + _dice.Next(10) + (guard == null ? 0 : 2) > agent.Sheet.Loyalty + 2;
        await NotifyAsync(host, $":dagger_knife: {catcher} caught a spy at {agent.Location.Name}, going by the name of {agent.Id[4..]}. " +
            (named ? $"Before the end they confessed to serving *{_state.KingOf(agent.FactionId)?.Id ?? agent.FactionId}*."
                   : "They died without saying whom they served."));
        await SetStateAsync(agent, agent.State with { Caught = true });
        var days = _state.KingOf(agent.FactionId) is { } master ? _state.Map.ShortestTravelTime(agent.Location, master.Location) ?? 1 : 1;
        _state.Scheduler.Schedule(new AgentLostNewsEvent(agent.Id, _state.Clock.After(days)));
        return true;
    }

    private async Task SendAwayAsync(Agent fili, King host)
    {
        StopWork(fili);
        await RememberAsync(fili, $"{host.Id} sent me away from court in disgrace.", host.Id);
        await SetStateAsync(fili, fili.State with
        {
            PostedTo = null, Suspicion = 0, Stance = Stance.Home, Expelled = true,
            BarredFrom = (fili.State.BarredFrom ?? []).Append(host.FactionId).Distinct().ToList()
        });
        if (_state.KingOf(fili.FactionId) is { } king) March.Begin(_state, fili, king.Location);
    }

    private async Task HandleAgentLostNewsAsync(AgentLostNewsEvent e)
    {
        if (_state.Entities.Get<Agent>(e.TargetEntityId) is not { } agent) return;
        await SettleSilverAsync(agent.FactionId);
        await RemoveAgentAsync(agent);
        if (_state.KingOf(agent.FactionId) is { } king)
            await NotifyAsync(king, $":skull: Travellers from {agent.Location.Name} say a spy was caught there and put to death. It was *{agent.Id}*. " +
                "Nobody can tell you whether they gave up your name.");
    }

    // ── What they learn ──────────────────────────────────────────────────────

    // Something to be learned at a court. Key stops it being reported twice.
    private record Finding(Stance Needs, string Key, string Text, Sighting? Sighting = null);

    private async Task GatherAsync(Agent agent, King king, King host, AgentCounsel? counsel)
    {
        var talent = agent.IsSpy || agent.State.Stance == Stance.Spy ? agent.Sheet.Guile : agent.Sheet.Charisma;
        var atHome = agent.Sheet.FosteredIn != null && host.Location.ParentTuath?.Province.Name == agent.Sheet.FosteredIn;
        var score = 1 + _dice.Next(10) + (talent + agent.Sheet.Intelligence) / 2 + (atHome ? 2 : 0) + (counsel?.Insight ?? 0);
        var count = score < 9 ? 0 : score < 13 ? 1 : score < 17 ? 2 : 3;
        if (count == 0) return;

        var told = agent.State.Told ?? [];
        var found = FindingsAt(host, king, agent)
            .Where(f => f.Needs <= agent.State.Stance && !told.Contains(f.Key))
            .OrderByDescending(f => f.Needs).ThenBy(_ => _dice.Next())
            .Take(count).ToList();
        if (found.Count == 0) return; // nothing new, so no messenger

        await SetStateAsync(agent, agent.State with { Told = told.Concat(found.Select(f => f.Key)).TakeLast(MemorySize).ToList() });

        var voice = string.IsNullOrWhiteSpace(counsel?.Voice) ? "" : $"_{counsel.Voice}_\n";
        Courier.Send(_state, agent, king, king.Location,
            $"{voice}From {host.Id}'s seat at {host.Location.Name}:\n" + string.Join("\n", found.Select(f => $"• {f.Text}")),
            found.Where(f => f.Sighting != null).Select(f => f.Sighting! with { ReportedBy = agent.Id }).ToList());
    }

    // Agents learn what the court knows, which is no fresher or truer than the host's own reports.
    private IEnumerable<Finding> FindingsAt(King host, King king, Agent agent)
    {
        var silver = _state.Silver.Balance(host.FactionId);
        var mood = silver < 10 ? "The feasting is thin. Silver must be short."
            : silver < 50 ? "They live well enough, without show."
            : silver < 150 ? "The hall is comfortable and the king gives good gifts."
            : "There is silver on every table.";
        yield return new Finding(Stance.Courtly, "mood:" + mood, mood);
        yield return new Finding(Stance.Probe, $"silver:{Math.Round(silver / 20)}", $"The treasury holds about {silver:0} oz of silver.");

        foreach (var guest in FieldReport.Company(_state, host).OfType<Agent>().Where(a => a != agent && a.FactionId != king.FactionId && a.FactionId != host.FactionId))
            yield return new Finding(Stance.Courtly, "guest:" + guest.Id, $"{guest.Id} of {guest.FactionId} is a guest here.", FieldReport.See(_state, guest, agent));

        foreach (var s in _state.Intel.KnownTo(host.FactionId).ToList())
        {
            if (s.FactionId == king.FactionId || s.SubjectType is EntityType.King or EntityType.Messenger) continue;
            if (_state.Intel.LastKnown(king.FactionId, s.SubjectId) is { } known && known.SeenAt >= s.SeenAt) continue;

            var own = s.FactionId == host.FactionId;
            var needs = s.SubjectType is EntityType.Envoy or EntityType.Spy ? Stance.Spy : own ? Stance.Listen : Stance.Probe;
            var age = _state.Clock.DaysBetween(s.SeenAt, _state.Clock.Now);
            yield return new Finding(needs, $"unit:{s.SubjectId}:{s.SeenAt.Ticks}",
                $"{(own ? "Their own" : "They have word of")} {s.SubjectId}{(own ? "" : $" of {s.FactionId}")}" +
                (s.SubjectType == EntityType.Army ? $", {s.Size} strong," : "") +
                $" {(own ? "was last reported" : "")} at {s.RegionName}".Replace("  ", " ") +
                (s.HeadingTo == null ? "" : own ? $", bound for {s.HeadingTo}" : $", on the road to {s.HeadingTo}") +
                $" ({(age < 0.05 ? "today" : $"{age:0.#} game-days ago")}).", s);
        }

        foreach (var m in _state.Entities.AllOf<Messenger>())
        {
            var letter = m.Payload;
            if (_state.Entities.Get(letter.SenderId) is not King from || _state.Entities.Get(letter.RecipientId) is not King to) continue;
            if (from == king || to == king) continue;
            var here = from == host || (to == host && m.Location == host.Location);
            if (!here || _state.Clock.DaysBetween(letter.SentAt, _state.Clock.Now) > LetterDays) continue;
            var text = letter.Content.Replace("\n", " ");
            yield return new Finding(Stance.Spy, "letter:" + letter.Id,
                $"I read a letter from {from.Id} to {to.Id}: \"{(text.Length > 300 ? text[..300] + "…" : text)}\"");
        }
    }

    // ── Intercepting messages ────────────────────────────────────────────────

    // Any messenger can be waylaid, including one carrying a spy's report of an earlier interception.
    // The message is copied and goes on its way, so nobody knows unless the messenger notices.
    private async Task HandleMessengerPassesAsync(MessengerPassesEvent e)
    {
        if (_state.Entities.Get<Messenger>(e.TargetEntityId) is not { IsAlive: true } messenger
            || _state.Map.GetRegion(e.RegionName) is not { } here || _state.Map.GetRegion(e.TowardName) is not { } toward) return;

        var message = messenger.Payload;
        var target = _state.Addressee(message.RecipientId);
        var watchers = _state.Entities.AllOf<Agent>()
            .Where(a => a.Location == here && CanIntercept(a))
            .Where(a => a.FactionId != messenger.FactionId && a.FactionId != target?.FactionId
                && !message.Lineage.Contains(a.FactionId) && !messenger.CopiedBy.Contains(a.FactionId))
            .GroupBy(a => a.FactionId)
            .Select(g => g.OrderByDescending(InterceptChance).First())
            .ToList();

        foreach (var agent in watchers)
        {
            if (_state.Silver.Balance(agent.FactionId) <= 0 || _state.KingOf(agent.FactionId) is not { } king) continue;
            if (_dice.NextDouble() * 100 >= InterceptChance(agent)) continue;

            var noticed = _dice.NextDouble() * 100 < Math.Clamp(12 + messenger.Sheet.Intelligence * 1.8 - (agent.Sheet.Guile - 5) * 3, 3, 50);
            var copy = new MessageCopiedPayload(messenger.Id, agent.FactionId, here.Name, noticed);
            RecordCopy(messenger, copy);
            await LogAsync("MessageCopied", copy);
            // Don't let a spy at court report the same letter again.
            await SetStateAsync(agent, agent.State with { Told = (agent.State.Told ?? []).Append("letter:" + message.Id).TakeLast(MemorySize).ToList() });

            var text = message.Content.Length > 800 ? message.Content[..800] + "…" : message.Content;
            Courier.Send(_state, agent, king, king.Location,
                $"At {here.Name} I got at a messenger from {NameOfSender(message)} to {message.RecipientId}. They carried this:\n\"{text}\"" +
                (noticed ? "\nI fear the messenger noticed." : ""),
                (message.Report ?? []).Where(s => s.FactionId != agent.FactionId).Select(s => s with { ReportedBy = agent.Id }).ToList(),
                [.. message.Lineage, agent.FactionId]);
        }

        if (!await StoppedByForceAsync(messenger, here) && here != toward) Courier.RideOn(_state, messenger.Id, here, toward);
        await PersistChangesAsync();
    }

    // At work where they were sent, and paid.
    private bool IsEmbedded(Agent a) =>
        a.March == null && !a.State.Caught && PostOf(a) == a.Location && _state.Silver.Balance(a.FactionId) > 0;

    // Spies embedded in a settlement, anyone told to spy at a court, and a spy hunter at home.
    private bool CanIntercept(Agent a) => a.March == null && !a.State.Caught && a.State.Stance switch
    {
        Stance.Embedded or Stance.Spy => IsEmbedded(a),
        Stance.Home => a.IsSpy && _state.KingOf(a.FactionId)?.Location == a.Location,
        _ => false
    };

    // Percent. An average embedded spy gets at about two messages in five. A fili is watched more
    // closely, and a spy hunter has other work.
    private static double InterceptChance(Agent a) =>
        (a.Sheet.Guile + a.Sheet.Intelligence) * (a.IsSpy && a.State.Stance != Stance.Home ? 4 : 2.5);

    private static void RecordCopy(Messenger messenger, MessageCopiedPayload copy)
    {
        messenger.CopiedBy.Add(copy.FactionId);
        if (copy.Noticed) messenger.TamperedAt ??= copy.RegionName;
    }

    // ── Bookkeeping ──────────────────────────────────────────────────────────

    private async Task SetStateAsync(Agent agent, AgentState state)
    {
        agent.State = state;
        await LogAsync("AgentChanged", new AgentChangedPayload(agent.Id, state));
    }

    // Call before anything that changes income or wages, or to add or take silver.
    private async Task SettleSilverAsync(string factionId, double change = 0)
    {
        var balance = Math.Max(0, _state.Silver.Balance(factionId) + change);
        _state.Silver.Set(factionId, balance, _state.Clock.Now);
        await LogAsync("SilverSettled", new SilverSettledPayload(factionId, balance, _state.Clock.Now));
    }

    private async Task RemoveAgentAsync(Agent agent)
    {
        StopWork(agent);
        Forget(agent);
        await LogAsync("AgentGone", new AgentGonePayload(agent.Id));
        await PersistChangesAsync();
    }

    private void Forget(Agent agent) => ForgetNpc(agent);

    private record AgentChangedPayload(string AgentId, AgentState State);
    private record MessageCopiedPayload(string MessengerId, string FactionId, string RegionName, bool Noticed);
    private record AgentGonePayload(string AgentId);
    private record SilverSettledPayload(string FactionId, double Balance, DateTime AsOf);
}
