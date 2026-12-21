using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SlackStrategyGame.GameLogic;

// What one player is allowed to see when looking at the map: who holds land (public, like
// "show rulers"), and where units were by the last word this player had of them.
public record MapViewer(string? FactionId, IReadOnlyList<Sighting> OwnForces, IReadOnlyList<Sighting> Rivals,
    IReadOnlyDictionary<string, string> RulerByFaction, Map Map, GameClock Clock)
{
    public static MapViewer For(GameState state, string? slackUserId)
    {
        var kings = state.Entities.AllOf<King>().Where(k => k.SlackUserId != GameEngine.NoPlayer).ToList();
        var me = kings.FirstOrDefault(k => k.SlackUserId == slackUserId);
        var known = me == null
            ? new List<Sighting>()
            : state.Intel.KnownTo(me.FactionId).OrderBy(s => s.SubjectType).ThenBy(s => s.SubjectId).ToList();
        var rulers = kings.GroupBy(k => k.FactionId).ToDictionary(g => g.Key, g => g.First().Id);
        return new MapViewer(me?.FactionId,
            known.Where(s => s.FactionId == me?.FactionId).ToList(),
            // Seats are public, so rival rulers aren't news.
            known.Where(s => s.FactionId != me?.FactionId && s.SubjectType != EntityType.King).ToList(),
            rulers, state.Map, state.Clock);
    }

    // Finds a unit by its full id or bare name.
    public static Sighting? Find(IEnumerable<Sighting> units, string name)
    {
        var all = units.ToList();
        return all.FirstOrDefault(s => s.SubjectId.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? all.FirstOrDefault(s => s.SubjectId.Split(' ', 2) is [_, var bare] && bare.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    // "General Conall (last word 2.1 game-days ago, bound for Uí Maine Lár)"
    public string Label(Sighting s) => s.SubjectId +
        (s.SubjectType == EntityType.Army ? $", {s.Size} strong" : "") +
        (IsMine(s.FactionId) ? "" : $" of {s.FactionId}") +
        (s.SubjectType == EntityType.King ? "" : $" ({News(s)})");

    public string News(Sighting s)
    {
        var age = Clock.DaysBetween(s.SeenAt, Clock.Now);
        return (IsMine(s.FactionId) ? "last word " : "seen ") +
               (age < 0.05 ? "just now" : $"{age:0.#} game-days ago") +
               (s.HeadingTo == null ? "" : IsMine(s.FactionId) ? $", bound for {s.HeadingTo}" : $", on the road to {s.HeadingTo}");
    }

    public string? Here(IEnumerable<Sighting> units, Func<Region, bool> where)
    {
        var here = In(units, where).Select(Label).ToList();
        return here.Count == 0 ? null : string.Join("; ", here);
    }

    public IEnumerable<Sighting> In(IEnumerable<Sighting> units, Func<Region, bool> where) =>
        units.Where(s => Map.GetRegion(s.RegionName) is { } r && where(r));

    public bool IsMine(string? factionId) => factionId != null && factionId == FactionId;

    public string Holder(string? factionId) =>
        factionId == null ? "unclaimed"
        : IsMine(factionId) ? "yours"
        : RulerByFaction.TryGetValue(factionId, out var king) ? $"{king}'s" : factionId;
}

public static class MapRenderer
{
    private const int CellWidth = 7;

    public static string RenderMap(Map map, MapViewer viewer)
    {
        var provinces = map.AllProvinces.ToList();
        int maxRow = provinces.Max(p => p.GridRow);
        int maxCol = provinces.Max(p => p.GridCol);
        var byCell = provinces.ToDictionary(p => (p.GridRow, p.GridCol));

        var sb = new StringBuilder();
        sb.AppendLine($"*{map.Name}*");
        sb.AppendLine("```");
        for (int r = 0; r <= maxRow; r++)
        {
            var line = new StringBuilder();
            for (int c = 0; c <= maxCol; c++)
            {
                if (!byCell.TryGetValue((r, c), out var p)) { line.Append(' ', CellWidth); continue; }
                var held = p.AllTCs().Any(tc => viewer.IsMine(tc.OwnedByFactionId));
                var forces = viewer.In(viewer.OwnForces, l => l.ParentTuath?.Province == p).Any();
                var rivals = viewer.In(viewer.Rivals, l => l.ParentTuath?.Province == p).Any();
                var cell = (held ? $"[{p.Abbrev}]" : $" {p.Abbrev} ") + (forces ? "•" : "") + (rivals ? "!" : "");
                line.Append(cell.PadRight(CellWidth));
            }
            sb.AppendLine(line.ToString().TrimEnd());
        }
        sb.AppendLine("```");
        if (viewer.FactionId != null)
            sb.AppendLine("_[ABC] you hold land there   • your people were last reported there   ! rivals were last seen there_");
        sb.AppendLine();

        foreach (var p in provinces.OrderBy(p => p.GridRow).ThenBy(p => p.GridCol))
        {
            var borders = string.Join(", ", map.NeighboringProvinces(p).Select(n => n.Abbrev).OrderBy(a => a));
            sb.AppendLine($"*{p.Abbrev}* {p.Name} ({p.Terrain}): {p.Tuatha.Count} tuatha, {HoldingSummary(p.Tuatha, viewer)}. Borders {borders}.");
        }

        if (viewer.OwnForces.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("*Your people, by their last reports:*");
            foreach (var s in viewer.OwnForces)
                sb.AppendLine(Line(s, viewer));
        }

        if (viewer.Rivals.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("*Rivals, where they were last seen:*");
            foreach (var s in viewer.Rivals)
                sb.AppendLine(Line(s, viewer));
        }

        sb.AppendLine();
        sb.Append("_More: show province [name], show tuath [name], show tc [place], show route to [place]_");
        return sb.ToString();
    }

    public static string RenderProvince(Map map, Province province, MapViewer viewer)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"*{province.Name}* ({province.Abbrev}, {province.Terrain})");
        sb.AppendLine($"Borders: {string.Join(", ", map.NeighboringProvinces(province).Select(n => n.Name).OrderBy(n => n))}");
        sb.AppendLine();
        sb.AppendLine("Tuatha:");
        foreach (var tuath in province.Tuatha)
        {
            sb.AppendLine($"• {tuath.Name}: {tuath.TrichaCeata.Count} tricha cét, {TuathHolder(tuath, viewer)}" +
                          Presence(viewer, l => l.ParentTuath == tuath));
        }
        return sb.ToString().TrimEnd();
    }

    public static string RenderTuath(Tuath tuath, MapViewer viewer)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"*{tuath.Name}* in {tuath.Province.Name}: {TuathHolder(tuath, viewer)}");
        sb.AppendLine();
        sb.AppendLine("Tricha cét:");
        foreach (var tc in tuath.TrichaCeata)
        {
            sb.AppendLine($"• {tc.Name} ({tc.Terrain}), {viewer.Holder(tc.OwnedByFactionId)}" +
                          Presence(viewer, l => l == tc));
        }
        return sb.ToString().TrimEnd();
    }

    // One tricha cét and every road out of it.
    public static string RenderRegion(Region region, MapViewer viewer)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"*{region.Name}* ({region.Terrain}), {Where(region, includeSelf: false)}. Held: {viewer.Holder(region.OwnedByFactionId)}.");
        if (viewer.Here(viewer.OwnForces, l => l == region) is { } own) sb.AppendLine($"Your people here: {own}");
        if (viewer.Here(viewer.Rivals, l => l == region) is { } rivals) sb.AppendLine($"Rivals here: {rivals}");
        sb.AppendLine();
        sb.AppendLine("Roads:");
        foreach (var (n, days) in region.Neighbors.OrderBy(kv => kv.Value).ThenBy(kv => kv.Key.Name))
        {
            var note = n.ParentTuath?.Province != region.ParentTuath?.Province ? $" (into {n.ParentTuath?.Province.Name})"
                     : n.ParentTuath != region.ParentTuath ? $" (into {n.ParentTuath?.Name})" : "";
            sb.AppendLine($"• {n.Name}{note}: {days:0.#} {Days(days)}, {viewer.Holder(n.OwnedByFactionId)}");
        }
        return sb.ToString().TrimEnd();
    }

    public static string RenderRoute(Route route, MapViewer viewer)
    {
        var from = route.Stops[0];
        var to = route.Stops[^1];
        if (route.Stops.Count == 1) return $"You're already at {to.Name}.";

        var sb = new StringBuilder();
        sb.AppendLine($"*{from.Name}* to *{to.Name}*: {route.Days:0.#} game-days, {route.Stops.Count - 1} legs.");
        double total = 0;
        for (int i = 1; i < route.Stops.Count; i++)
        {
            var prev = route.Stops[i - 1];
            var stop = route.Stops[i];
            var leg = prev.TravelTimeTo(stop) ?? 0;
            total += leg;
            var entering = stop.ParentTuath?.Province != prev.ParentTuath?.Province ? $", entering {stop.ParentTuath?.Province.Name}" : "";
            sb.AppendLine($"{i}. {stop.Name} (day {total:0.#}{entering}), {viewer.Holder(stop.OwnedByFactionId)}");
        }
        return sb.ToString().TrimEnd();
    }

    // One unit on its own line, e.g. "• General Conall (last word 2 game-days ago) at Uí Maine Lár in ..."
    public static string Line(Sighting s, MapViewer viewer) =>
        $"• {viewer.Label(s)} at {(viewer.Map.GetRegion(s.RegionName) is { } r ? Where(r) : s.RegionName)}";

    private static string Presence(MapViewer viewer, Func<Region, bool> where) =>
        (viewer.Here(viewer.OwnForces, where) is { } own ? $". Yours: {own}" : "") +
        (viewer.Here(viewer.Rivals, where) is { } rivals ? $". Rivals: {rivals}" : "");

    private static string Days(double d) => d == 1 ? "day" : "days";

    private static string Where(Region r, bool includeSelf = true)
    {
        var parts = new List<string>();
        if (includeSelf) parts.Add(r.Name);
        if (r.ParentTuath != null) parts.Add($"in {r.ParentTuath.Name}, {r.ParentTuath.Province.Name}");
        return string.Join(" ", parts);
    }

    private static string TuathHolder(Tuath tuath, MapViewer viewer)
    {
        if (tuath.OwnerFactionId != null || tuath.TrichaCeata.All(tc => tc.OwnedByFactionId == null))
            return viewer.Holder(tuath.OwnerFactionId);
        return "divided: " + string.Join(", ", tuath.TrichaCeata
            .GroupBy(tc => tc.OwnedByFactionId)
            .Select(g => $"{g.Count()} {viewer.Holder(g.Key)}"));
    }

    // e.g. "1 yours, 1 King Niall's, 3 unclaimed"
    private static string HoldingSummary(IEnumerable<Tuath> tuatha, MapViewer viewer)
    {
        var groups = tuatha
            .GroupBy(t => t.OwnerFactionId ?? (t.TrichaCeata.Any(tc => tc.OwnedByFactionId != null) ? "\0divided" : null))
            .Select(g => (Key: g.Key, Count: g.Count()))
            .OrderBy(g => g.Key == null ? 2 : viewer.IsMine(g.Key) ? 0 : 1)
            .Select(g => $"{g.Count} {(g.Key == "\0divided" ? "divided" : viewer.Holder(g.Key))}");
        return string.Join(", ", groups);
    }
}
