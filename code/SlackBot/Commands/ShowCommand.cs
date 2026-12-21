using System.Linq;
using System.Threading.Tasks;
using SlackStrategyGame.GameLogic;

namespace SlackStrategyGame.SlackBot.Commands;

public class ShowCommand : ICommand
{
    private readonly GameState _state;

    public ShowCommand(GameState state) => _state = state;

    public string Help =>
        "show map                    — ASCII overview of all provinces\n" +
        "show region [name]          — detail on a province and its tuatha\n" +
        "show tuath [name]           — detail on a tuath and its tricha ceata\n" +
        "show generals               — list your generals and their locations\n" +
        "show general [name]         — full detail on a specific general\n" +
        "show armies                 — list your armies\n" +
        "show army [name]            — full detail on a specific army\n" +
        "show status                 — summary of your kingdom\n" +
        "show rulers                 — every ruler in the game and their seat";

    public bool Matches(string text) =>
        text.StartsWith("show", System.StringComparison.OrdinalIgnoreCase);

    public Task<string> ExecuteAsync(string userId, string text)
    {
        var sub = text.Trim();
        if (sub.StartsWith("show", System.StringComparison.OrdinalIgnoreCase))
            sub = sub.Substring("show".Length).Trim();

        if (sub.Equals("map", System.StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(MapRenderer.RenderMap(_state.Map));

        if (sub.StartsWith("region ", System.StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(ShowRegion(sub.Substring("region ".Length).Trim()));

        if (sub.StartsWith("tuath ", System.StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(ShowTuath(sub.Substring("tuath ".Length).Trim()));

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
            "Unknown show command. Available:\n" +
            "• show map\n" +
            "• show region [name]\n" +
            "• show tuath [name]\n" +
            "• show generals\n" +
            "• show general [name]\n" +
            "• show armies\n" +
            "• show army [name]\n" +
            "• show status\n" +
            "• show rulers");
    }

    private string ShowRegion(string name)
    {
        var province = _state.Map.FindProvince(name);
        if (province == null) return $"No province found matching '{name}'.";
        return MapRenderer.RenderProvince(province);
    }

    private string ShowTuath(string name)
    {
        var tuath = _state.Map.FindTuath(name);
        if (tuath == null) return $"No tuath found matching '{name}'.";
        return MapRenderer.RenderTuath(tuath);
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
