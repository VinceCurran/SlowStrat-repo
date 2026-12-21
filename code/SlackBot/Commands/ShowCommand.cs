using System.Linq;
using System.Threading.Tasks;
using SlackStrategyGame.GameLogic;

namespace SlackStrategyGame.SlackBot.Commands;

public class ShowCommand : ICommand
{
    private readonly GameState _state;

    public ShowCommand(GameState state) => _state = state;

    public string Help =>
        "show map                    — overview of Ireland: who holds what, and where your people are\n" +
        "show province [name]        — a province, its tuatha and who holds them (also: show region)\n" +
        "show tuath [name]           — a tuath and its tricha cét\n" +
        "show tc [place]             — one tricha cét and every road out of it, with travel days\n" +
        "show route to [place]       — fastest way from your seat; or show route [from] to [place]\n" +
        "show generals               — list your generals and their locations\n" +
        "show general [name]         — full detail on a specific general\n" +
        "show armies                 — list your armies\n" +
        "show army [name]            — full detail on a specific army\n" +
        "show status                 — summary of your kingdom\n" +
        "show rulers                 — every ruler in the game and their seat\n" +
        "Place names ignore accents and can be shortened, e.g. *show tc ui maine thoir*.";

    public bool Matches(string text) =>
        text.StartsWith("show", System.StringComparison.OrdinalIgnoreCase);

    public Task<string> ExecuteAsync(string userId, string text)
    {
        var sub = text.Trim();
        if (sub.StartsWith("show", System.StringComparison.OrdinalIgnoreCase))
            sub = sub.Substring("show".Length).Trim();

        if (sub.Equals("map", System.StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(MapRenderer.RenderMap(_state.Map, MapViewer.For(_state, userId)));

        if (TryArg(sub, "province", out var provinceName) || TryArg(sub, "region", out provinceName))
            return Task.FromResult(ShowProvince(userId, provinceName));

        if (TryArg(sub, "tuath", out var tuathName))
            return Task.FromResult(ShowTuath(userId, tuathName));

        if (TryArg(sub, "tc", out var place) || TryArg(sub, "place", out place))
            return Task.FromResult(ShowPlace(userId, place));

        if (TryArg(sub, "route", out var route))
            return Task.FromResult(ShowRoute(userId, route));

        if (sub.Equals("generals", System.StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(ShowGenerals(userId));

        if (sub.StartsWith("general ", System.StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(ShowGeneral(userId, sub.Substring("general ".Length).Trim()));

        if (sub.Equals("armies", System.StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(ShowArmies(userId));

        if (sub.StartsWith("army ", System.StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(ShowArmy(userId, sub.Substring("army ".Length).Trim()));

        if (sub.Equals("rulers", System.StringComparison.OrdinalIgnoreCase) ||
            sub.Equals("kings", System.StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(ShowRulers(userId));

        if (sub.Equals("status", System.StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(ShowStatus(userId));

        return Task.FromResult(
            "Unknown show command. Type *help* for the list, or try *show map*.");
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
                             "[from] can be a place or one of your generals.";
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
            from = viewer.OwnForces.FirstOrDefault(e =>
                       e.Id.Equals(fromText, System.StringComparison.OrdinalIgnoreCase) ||
                       (e.Id.Split(' ', 2) is [_, var bare] && bare.Equals(fromText, System.StringComparison.OrdinalIgnoreCase)))?.Location;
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

    private string ShowGenerals(string userId)
    {
        var king = GetKing(userId);
        if (king == null) return "You don't rule a kingdom yet. Type *join [name]* to claim one.";

        var generals = _state.Entities.AllOf<General>()
            .Where(g => g.FactionId == king.FactionId)
            .ToList();

        return generals.Count == 0
            ? "You have no generals."
            : "Your generals:\n" + string.Join("\n", generals.Select(g => $"• {g.Id} — {g.Location.Name}"));
    }

    private string ShowGeneral(string userId, string name)
    {
        var king = GetKing(userId);
        if (king == null) return "You don't rule a kingdom yet. Type *join [name]* to claim one.";

        var general = _state.Entities.AllOf<General>()
            .Where(g => g.FactionId == king.FactionId)
            .FirstOrDefault(g => g.Id.Contains(name, System.StringComparison.OrdinalIgnoreCase));

        if (general == null) return $"No general found matching '{name}'.";

        return $"*{general.Id}*\n" +
               $"Location: {general.Location.Name}\n" +
               $"Faction:  {general.FactionId}";
    }

    private string ShowArmies(string userId)
    {
        var king = GetKing(userId);
        if (king == null) return "You don't rule a kingdom yet. Type *join [name]* to claim one.";

        var armies = _state.Entities.AllOf<Army>()
            .Where(a => a.FactionId == king.FactionId)
            .ToList();

        return armies.Count == 0
            ? "You have no armies."
            : "Your armies:\n" + string.Join("\n", armies.Select(a => $"• {a.Id} — {a.Location.Name} (size: {a.Size})"));
    }

    private string ShowArmy(string userId, string name)
    {
        var king = GetKing(userId);
        if (king == null) return "You don't rule a kingdom yet. Type *join [name]* to claim one.";

        var army = _state.Entities.AllOf<Army>()
            .Where(a => a.FactionId == king.FactionId)
            .FirstOrDefault(a => a.Id.Contains(name, System.StringComparison.OrdinalIgnoreCase));

        if (army == null) return $"No army found matching '{name}'.";

        return $"*{army.Id}*\n" +
               $"Location: {army.Location.Name}\n" +
               $"Size:     {army.Size}\n" +
               $"Faction:  {army.FactionId}";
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

        var generals = _state.Entities.AllOf<General>().Count(g => g.FactionId == king.FactionId);
        var armies   = _state.Entities.AllOf<Army>().Count(a => a.FactionId == king.FactionId);

        var ownedTuatha = _state.Map.AllTuatha
            .Count(t => t.OwnerFactionId == king.FactionId);
        var totalTuatha = _state.Map.AllTuatha.Count();

        return $"*{king.FactionId}*\n" +
               $"Generals: {generals}\n" +
               $"Armies:   {armies}\n" +
               $"Tuatha:   {ownedTuatha}/{totalTuatha}";
    }
}
