using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using SlackStrategyGame.GameLogic;

namespace SlackStrategyGame.SlackBot.Commands;

public class ShowCommand : ICommand
{
    private static readonly Regex Form = new(
        @"^show\s+(?:(?:map|court|people|lords|generals|armies|agents|spies|envoys|filid|filis|diplomats|silver|treasury|money|rulers|kings|enemies|rivals|status)" +
        @"|(?:province|region|tuath|tc|place|route|lord|general|army|agent|spy|fili|envoy|diplomat)(?:\s.+)?)$", RegexOptions.IgnoreCase);

    private readonly GameState _state;
    private readonly GameEngine _game;

    public ShowCommand(GameState state, GameEngine game)
    {
        _state = state;
        _game = game;
    }

    public string Help =>
        "show map                    — overview of Ireland: who holds what, and where your people were last reported\n" +
        "show province [name]        — a province, its tuatha and who holds them (also: show region)\n" +
        "show tuath [name]           — a tuath and its tricha cét\n" +
        "show tc [place]             — one tricha cét and every road out of it, with travel days\n" +
        "show route to [place]       — fastest way from your seat; or show route [from] to [place]\n" +
        "show court                  — everyone who serves you, and when each of them last wrote\n" +
        "show lords                  — your lords and where they last reported from\n" +
        "show lord [name]            — one lord's background, what you have made of them, and the letters between you\n" +
        "show generals               — list your generals and where they last reported from\n" +
        "show general [name]         — one general's background, what you have made of them, and latest news\n" +
        "show armies                 — list your armies\n" +
        "show army [name]            — the latest news of one army\n" +
        "show agents                 — your filid and spies: where they are, their orders and their pay\n" +
        "show agent [name]           — one fili or spy's background, what you have made of them, and latest news\n" +
        "show silver                 — your treasury, income and wages\n" +
        "show enemies                — rival generals and armies your people have seen, and where\n" +
        "show status                 — summary of your kingdom\n" +
        "show rulers                 — every ruler in the game and their seat\n" +
        "Place names ignore accents and can be shortened, e.g. *show tc ui maine thoir*.";

    public bool Matches(string text) =>
        text.StartsWith("show", System.StringComparison.OrdinalIgnoreCase);

    public bool Fits(string text) => Form.IsMatch(text.Trim());

    public Task<string> ExecuteAsync(string userId, string text) =>
        _game.ReadAsync(() => Show(userId, text));

    private string Show(string userId, string text)
    {
        var sub = text.Trim();
        if (sub.StartsWith("show", System.StringComparison.OrdinalIgnoreCase))
            sub = sub.Substring("show".Length).Trim();

        if (sub.Equals("map", System.StringComparison.OrdinalIgnoreCase))
            return MapRenderer.RenderMap(_state.Map, MapViewer.For(_state, userId));

        if (TryArg(sub, "province", out var provinceName) || TryArg(sub, "region", out provinceName))
            return ShowProvince(userId, provinceName);

        if (TryArg(sub, "tuath", out var tuathName))
            return ShowTuath(userId, tuathName);

        if (TryArg(sub, "tc", out var place) || TryArg(sub, "place", out place))
            return ShowPlace(userId, place);

        if (TryArg(sub, "route", out var route))
            return ShowRoute(userId, route);

        if (sub.Equals("court", System.StringComparison.OrdinalIgnoreCase) || sub.Equals("people", System.StringComparison.OrdinalIgnoreCase))
            return ShowCourt(userId);

        if (sub.Equals("lords", System.StringComparison.OrdinalIgnoreCase))
            return ShowUnits(userId, EntityType.Lord, "lords");

        if (sub.StartsWith("lord ", System.StringComparison.OrdinalIgnoreCase))
            return ShowUnit(userId, EntityType.Lord, "lord", sub.Substring("lord ".Length).Trim());

        if (sub.Equals("generals", System.StringComparison.OrdinalIgnoreCase))
            return ShowUnits(userId, EntityType.General, "generals");

        if (sub.StartsWith("general ", System.StringComparison.OrdinalIgnoreCase))
            return ShowUnit(userId, EntityType.General, "general", sub.Substring("general ".Length).Trim());

        if (sub.Equals("armies", System.StringComparison.OrdinalIgnoreCase))
            return ShowUnits(userId, EntityType.Army, "armies");

        if (sub.StartsWith("army ", System.StringComparison.OrdinalIgnoreCase))
            return ShowUnit(userId, EntityType.Army, "army", sub.Substring("army ".Length).Trim());

        if (sub.ToLowerInvariant() is "agents" or "spies" or "envoys" or "filid" or "filis" or "diplomats")
            return ShowAgents(userId);

        foreach (var word in new[] { "agent", "spy", "fili", "envoy", "diplomat" })
            if (TryArg(sub, word, out var agentName)) return ShowAgent(userId, agentName);

        if (sub.ToLowerInvariant() is "silver" or "treasury" or "money")
            return ShowSilver(userId);

        if (sub.Equals("rulers", System.StringComparison.OrdinalIgnoreCase) ||
            sub.Equals("kings", System.StringComparison.OrdinalIgnoreCase))
            return ShowRulers(userId);

        if (sub.Equals("enemies", System.StringComparison.OrdinalIgnoreCase) ||
            sub.Equals("rivals", System.StringComparison.OrdinalIgnoreCase))
            return ShowRivals(userId);

        if (sub.Equals("status", System.StringComparison.OrdinalIgnoreCase))
            return ShowStatus(userId);

        return "Unknown show command. Type *help* for the list, or try *show map*.";
    }

    private static bool TryArg(string sub, string word, out string arg)
    {
        arg = "";
        if (sub.Equals(word, System.StringComparison.OrdinalIgnoreCase)) return true;
        if (!sub.StartsWith(word + " ", System.StringComparison.OrdinalIgnoreCase)) return false;
        arg = sub[(word.Length + 1)..].Trim();
        return true;
    }

    private string ShowProvince(string userId, string name)
    {
        if (name.Length == 0) return "Which province? e.g. *show province Meath*. The provinces are listed in *show map*.";
        var matches = _state.Map.FindProvinceMatches(name);
        if (matches.Count == 0) return $"No province matches '{name}'. The provinces are listed in *show map*.";
        if (matches.Count > 1) return $"'{name}' could be {string.Join(" or ", matches.Select(p => p.Name))}.";
        return MapRenderer.RenderProvince(_state.Map, matches[0], MapViewer.For(_state, userId));
    }

    private string ShowTuath(string userId, string name)
    {
        if (name.Length == 0) return "Which tuath? e.g. *show tuath Uí Maine*. *show province [name]* lists them.";
        var matches = _state.Map.FindTuathMatches(name);
        if (matches.Count == 0) return $"No tuath matches '{name}'. *show province [name]* lists the tuatha in a province.";
        if (matches.Count > 1) return $"'{name}' could be {string.Join(", ", matches.Take(6).Select(t => t.Name))}. Be more specific.";
        return MapRenderer.RenderTuath(matches[0], MapViewer.For(_state, userId));
    }

    private string ShowPlace(string userId, string name)
    {
        if (name.Length == 0) return "Which place? e.g. *show tc Uí Maine Thoir*.";
        var lookup = _state.Map.ResolveRegion(name);
        if (lookup.Region == null) return Map.DescribeFailure(name, lookup);
        return MapRenderer.RenderRegion(lookup.Region, MapViewer.For(_state, userId));
    }

    // "to [place]" starts from your seat; "[from] to [place]" starts from a place or one of your people.
    private string ShowRoute(string userId, string text)
    {
        const string usage = "Usage: *show route to [place]* from your seat, or *show route [from] to [place]*. " +
                             "[from] can be a place or one of your generals (from where they last reported).";
        string fromText, toText;
        if (text.StartsWith("to ", System.StringComparison.OrdinalIgnoreCase))
            (fromText, toText) = ("", text[3..].Trim());
        else
        {
            var sep = text.IndexOf(" to ", System.StringComparison.OrdinalIgnoreCase);
            if (sep < 0) return usage;
            (fromText, toText) = (text[..sep].Trim(), text[(sep + 4)..].Trim());
        }
        if (toText.Length == 0) return usage;

        var viewer = MapViewer.For(_state, userId);
        Region? from;
        if (fromText.Length == 0)
        {
            from = GetKing(userId)?.Location;
            if (from == null) return "You have no seat yet, so name where to start: *show route [from] to [place]*.";
        }
        else
        {
            from = MapViewer.Find(viewer.OwnForces, fromText) is { } unit ? _state.Map.GetRegion(unit.RegionName) : null;
            if (from == null)
            {
                var fromLookup = _state.Map.ResolveRegion(fromText);
                if (fromLookup.Region == null) return Map.DescribeFailure(fromText, fromLookup);
                from = fromLookup.Region;
            }
        }

        var toLookup = _state.Map.ResolveRegion(toText);
        if (toLookup.Region == null) return Map.DescribeFailure(toText, toLookup);

        var route = _state.Map.ShortestPath(from, toLookup.Region);
        return route == null
            ? $"There's no way from {from.Name} to {toLookup.Region.Name}."
            : MapRenderer.RenderRoute(route, viewer);
    }

    private King? GetKing(string userId) =>
        _state.Entities.AllOf<King>().FirstOrDefault(k => k.SlackUserId == userId);

    private const string NotJoined = "You don't rule a kingdom yet. Type *join [name]* to claim one.";

    // Everything about units below comes from reports that reached the player, never from their real positions.
    private string ShowUnits(string userId, EntityType type, string plural)
    {
        if (GetKing(userId) == null) return NotJoined;
        var viewer = MapViewer.For(_state, userId);
        var units = viewer.OwnForces.Where(s => s.SubjectType == type).ToList();
        return units.Count == 0
            ? $"You have no {plural}."
            : $"Your {plural}, by their last reports:\n" + string.Join("\n", units.Select(s => MapRenderer.Line(s, viewer)));
    }

    private string ShowUnit(string userId, EntityType type, string noun, string name)
    {
        if (GetKing(userId) == null) return NotJoined;
        var viewer = MapViewer.For(_state, userId);
        var units = viewer.OwnForces.Where(s => s.SubjectType == type).ToList();
        var unit = MapViewer.Find(units, name)
            ?? units.FirstOrDefault(s => s.SubjectId.Contains(name, System.StringComparison.OrdinalIgnoreCase));
        if (unit == null) return $"No {noun} of yours matches '{name}'.";

        return $"*{unit.SubjectId}*\n" +
               (_state.Entities.Get<Npc>(unit.SubjectId) is { } person ? $"_{person.Sheet.Background}_\n" : "") +
               $"Last reported at: {unit.RegionName}\n" +
               $"News: {viewer.News(unit)}\n" +
               (type == EntityType.Army ? $"Size: {unit.Size}\n" : "") +
               $"Faction: {unit.FactionId}\n" +
               Letters(GetKing(userId)!, unit.SubjectId) +
               (type != EntityType.Army ? $"_For fresh news: order {unit.SubjectId} to report_" : "");
    }

    // Orders and pay are what the player last asked for. Whether an agent is still alive to carry
    // them out is not something to give away here.
    private string ShowAgents(string userId)
    {
        if (GetKing(userId) is not { } king) return NotJoined;
        var viewer = MapViewer.For(_state, userId);
        var lines = viewer.OwnForces
            .Where(s => s.SubjectType is EntityType.Envoy or EntityType.Spy)
            .Select(s => (Seen: s, Agent: _state.Entities.Get<Agent>(s.SubjectId)))
            .Where(x => x.Agent != null)
            .Select(x => $"{MapRenderer.Line(x.Seen, viewer)}\n   Orders: {Orders(x.Agent!)}. {x.Agent!.State.PayPerDay:0} oz a game-day.")
            .ToList();
        return lines.Count == 0
            ? $"You have no filid or spies. Hire one with *recruit fili [name]* ({Agent.HireCost(EntityType.Envoy):0} oz of silver) or *recruit spy [name]* ({Agent.HireCost(EntityType.Spy):0} oz)."
            : "Your agents, by their last reports:\n" + string.Join("\n", lines) + "\n\n" + SilverLine(king);
    }

    private string ShowAgent(string userId, string name)
    {
        if (GetKing(userId) == null) return NotJoined;
        if (name.Length == 0) return ShowAgents(userId);
        var viewer = MapViewer.For(_state, userId);
        var seen = MapViewer.Find(viewer.OwnForces.Where(s => s.SubjectType is EntityType.Envoy or EntityType.Spy), name);
        if (seen == null || _state.Entities.Get<Agent>(seen.SubjectId) is not { } agent) return $"No fili or spy of yours is called '{name}'.";

        return $"*{agent.Id}*\n_{agent.Sheet.Background}_\n" +
               $"Last reported at: {seen.RegionName}\n" +
               $"News: {viewer.News(seen)}\n" +
               $"Orders: {Orders(agent)}\n" +
               $"Pay: {agent.State.PayPerDay:0} oz of silver a game-day" +
               (Letters(GetKing(userId)!, agent.Id) is { Length: > 0 } letters ? "\n" + letters.TrimEnd() : "");
    }

    private string ShowCourt(string userId)
    {
        if (GetKing(userId) is not { } king) return NotJoined;
        var viewer = MapViewer.For(_state, userId);
        var lines = viewer.OwnForces.Where(s => s.SubjectType is not (EntityType.King or EntityType.Army or EntityType.Messenger))
            .Select(s =>
            {
                var written = king.Record.LastOrDefault(r => r.About == s.SubjectId);
                return MapRenderer.Line(s, viewer) + (written == null ? "" : $"\n   Last letter between you: {Ago(written)}");
            }).ToList();
        return lines.Count == 0 ? "Nobody serves you yet. Start with *recruit general [name]*."
            : "Your people, by their last reports:\n" + string.Join("\n", lines) + "\n_Write to them with: send [name]: [message]. Silver helps too: grant 5 to [name]_";
    }

    // From the king's own record, so it holds nothing the player hasn't already sent or read.
    private string Letters(King king, string id)
    {
        var letters = king.Record.Where(r => r.About == id).TakeLast(6).ToList();
        return letters.Count == 0 ? "" : "Between you lately:\n" + string.Join("\n", letters.Select(r => $"• {Ago(r)}: {r.Text}")) + "\n";
    }

    private string Ago(Memory r)
    {
        var days = _state.Clock.DaysBetween(r.When, _state.Clock.Now);
        return days < 0.05 ? "just now" : $"{days:0.#} game-days ago";
    }

    private string Orders(Agent agent) =>
        agent.State.OrderedPlace is { } place
            ? new AgentOrder(false, null, Stance.Embedded, _state.Map.GetRegion(place)).Describe()
        : agent.State.OrderedTo is { } to && _state.KingOf(to) is { } host
            ? new AgentOrder(false, host, agent.State.OrderedStance).Describe()
            : agent.IsSpy ? "at home, rooting out enemy spies" : "at home";

    private string ShowSilver(string userId) =>
        GetKing(userId) is { } king
            ? SilverLine(king) + $"\nEach tricha cét you hold pays {Treasuries.RentPerTrichaCet:0.#} oz a game-day. Agents stop work when the silver runs out."
            : NotJoined;

    private string SilverLine(King king)
    {
        var (income, wages) = (_state.Silver.Income(king.FactionId), _state.Silver.Wages(king.FactionId));
        var balance = _state.Silver.Balance(king.FactionId);
        return $"Silver: {balance:0.#} oz. Income {income:0.#}, wages {wages:0.#} a game-day" +
               (wages > income ? $": gone in {balance / (wages - income):0.#} game-days." : ".");
    }

    private string ShowRivals(string userId)
    {
        if (GetKing(userId) == null) return NotJoined;
        var viewer = MapViewer.For(_state, userId);
        return viewer.Rivals.Count == 0
            ? "None of your people have reported seeing a rival's forces."
            : "*Rivals, where they were last seen:*\n" + string.Join("\n", viewer.Rivals
                .OrderByDescending(s => s.SeenAt)
                .Select(s => MapRenderer.Line(s, viewer) + (s.ReportedBy == null ? "" : $", reported by {s.ReportedBy}")));
    }

    // Public knowledge: who rules where. Nothing about armies or generals.
    private string ShowRulers(string userId)
    {
        var kings = _state.Entities.AllOf<King>()
            .Where(k => k.SlackUserId != GameEngine.NoPlayer)
            .OrderBy(k => k.Id)
            .ToList();
        if (kings.Count == 0) return "Nobody has claimed a kingdom yet. Type *join [name]* to be the first.";

        return "*Rulers of Ireland:*\n" + string.Join("\n", kings.Select(k =>
            $"• {k.Id} of {k.FactionId} — seat at {k.Location.Name}" + (k.SlackUserId == userId ? " (you)" : "")));
    }

    private string ShowStatus(string userId)
    {
        var king = GetKing(userId);
        if (king == null) return "You don't rule a kingdom yet. Type *join [name]* to claim one.";

        var lords    = _state.Entities.AllOf<Lord>().Count(l => l.FactionId == king.FactionId);
        var generals = _state.Entities.AllOf<General>().Count(g => g.FactionId == king.FactionId);
        var armies   = _state.Entities.AllOf<Army>().Count(a => a.FactionId == king.FactionId);

        var ownedTuatha = _state.Map.AllTuatha
            .Count(t => t.OwnerFactionId == king.FactionId);
        var totalTuatha = _state.Map.AllTuatha.Count();

        return $"*{king.FactionId}*\n" +
               $"Lords:    {lords}\n" +
               $"Generals: {generals}\n" +
               $"Armies:   {armies}\n" +
               $"Tuatha:   {ownedTuatha}/{totalTuatha}\n" +
               SilverLine(king);
    }
}
