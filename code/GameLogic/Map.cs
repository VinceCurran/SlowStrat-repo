using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SlackStrategyGame.GameLogic;

public class Map
{
    private readonly Dictionary<string, Region>   _regions   = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Province> _provinces = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Tuath>    _tuatha    = new(StringComparer.OrdinalIgnoreCase);

    public string Name { get; }

    public Map(string name = "Map") => Name = name;

    public IEnumerable<Province> AllProvinces => _provinces.Values;
    public IEnumerable<Tuath>    AllTuatha    => _tuatha.Values;
    public IEnumerable<Region>   AllRegions   => _regions.Values;

    public void AddRegion(Region region)     => _regions[region.Name]     = region;
    public void AddProvince(Province p)      => _provinces[p.Name]        = p;
    public void AddTuath(Tuath t)            => _tuatha[t.Name]           = t;

    // Exact lookups (case-insensitive). Used for names stored in the event log.
    public Region?   GetRegion(string name)  => _regions.TryGetValue(name,   out var r) ? r : null;
    public Province? GetProvince(string name)=> _provinces.TryGetValue(name, out var p) ? p : null;
    public Tuath?    GetTuath(string name)   => _tuatha.TryGetValue(name,    out var t) ? t : null;

    // ── Forgiving lookups for what players type ──────────────────────────
    // Accents, case and extra spaces are ignored ("ui maine thoir" finds "Uí Maine Thoir").
    // An exact name wins; otherwise a unique name that starts with, then contains, the text.

    public Province? FindProvince(string text) =>
        FindProvinceMatches(text) is [var only] ? only : null;

    public IReadOnlyList<Province> FindProvinceMatches(string text)
    {
        var abbrev = _provinces.Values.Where(p => p.Abbrev.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        return abbrev.Count > 0 ? abbrev : Match(_provinces.Values, p => p.Name, text);
    }

    public Tuath? FindTuath(string text) =>
        FindTuathMatches(text) is [var only] ? only : null;

    public IReadOnlyList<Tuath> FindTuathMatches(string text) => Match(_tuatha.Values, t => t.Name, text);

    // Resolves a place a player names as a destination. A tuath's name means its central tricha cét (Lár).
    public PlaceLookup ResolveRegion(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return new PlaceLookup(null, [], null);

        var regions = Match(_regions.Values, r => r.Name, text);
        if (regions is [var one]) return new PlaceLookup(one, [], null);

        var tuath = Match(_tuatha.Values, t => t.Name, text);
        if (tuath is [var t] && (regions.Count == 0 || Normalize(t.Name) == Normalize(text)))
            return new PlaceLookup(SeatOf(t), [], null);

        var province = FindProvince(text);
        if (province != null && Normalize(province.Name) == Normalize(text))
            return new PlaceLookup(null, [], province);

        if (regions.Count > 1) return new PlaceLookup(null, regions.Select(r => r.Name).ToList(), null);

        if (province != null)
            return new PlaceLookup(null, [], province);

        return new PlaceLookup(null, [], null);
    }

    public static Region SeatOf(Tuath tuath) =>
        tuath.TrichaCeata.FirstOrDefault(r => r.Name.EndsWith(" Lár")) ?? tuath.TrichaCeata[0];

    // Explains a failed ResolveRegion to the player.
    public static string DescribeFailure(string text, PlaceLookup lookup)
    {
        if (lookup.Candidates.Count > 0)
            return $"'{text}' could mean several places: {string.Join(", ", lookup.Candidates.Take(6))}" +
                   (lookup.Candidates.Count > 6 ? $" and {lookup.Candidates.Count - 6} more" : "") + ". Be more specific.";
        if (lookup.Province != null)
            return $"{lookup.Province.Name} is a whole province. Name a tuath or tricha cét in it, e.g. " +
                   $"{SeatOf(lookup.Province.Tuatha[0]).Name}. Type *show province {lookup.Province.Abbrev}* to list them.";
        return $"There's no place called '{text}'. Type *show map* or *show province [name]* to find one.";
    }

    private static IReadOnlyList<T> Match<T>(IEnumerable<T> items, Func<T, string> name, string text)
    {
        var q = Normalize(text);
        if (q.Length == 0) return [];
        var all = items.ToList();

        var exact = all.Where(i => Normalize(name(i)) == q).ToList();
        if (exact.Count > 0) return exact;

        var prefix = all.Where(i => Normalize(name(i)).StartsWith(q, StringComparison.Ordinal)).ToList();
        if (prefix.Count > 0) return prefix;

        return all.Where(i => Normalize(name(i)).Contains(q, StringComparison.Ordinal)).ToList();
    }

    public static string Normalize(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s.Trim().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsWhiteSpace(c)) { if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' '); continue; }
            sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString().TrimEnd();
    }

    // ── Travel ───────────────────────────────────────────────────────────

    // Shortest travel time in game-days between two regions, or null if there's no way through.
    public double? ShortestTravelTime(Region from, Region to) => ShortestPath(from, to)?.Days;

    // Dijkstra over the region graph; returns every stop from start to destination.
    public Route? ShortestPath(Region from, Region to)
    {
        if (from == to) return new Route([from], 0);

        var dist = new Dictionary<Region, double> { [from] = 0 };
        var prev = new Dictionary<Region, Region>();
        var pq = new PriorityQueue<Region, double>();
        pq.Enqueue(from, 0);

        while (pq.TryDequeue(out var current, out var currentDist))
        {
            if (current == to)
            {
                var stops = new List<Region> { to };
                while (prev.TryGetValue(stops[^1], out var p)) stops.Add(p);
                stops.Reverse();
                return new Route(stops, currentDist);
            }
            if (currentDist > dist.GetValueOrDefault(current, double.MaxValue)) continue;

            foreach (var (neighbor, travelDays) in current.Neighbors)
            {
                var newDist = currentDist + travelDays;
                if (newDist < dist.GetValueOrDefault(neighbor, double.MaxValue))
                {
                    dist[neighbor] = newDist;
                    prev[neighbor] = current;
                    pq.Enqueue(neighbor, newDist);
                }
            }
        }

        return null;
    }

    // Regions that can't be reached from the given start (empty when the map is connected).
    public IEnumerable<Region> UnreachableFrom(Region start)
    {
        var seen = new HashSet<Region> { start };
        var queue = new Queue<Region>([start]);
        while (queue.TryDequeue(out var r))
            foreach (var n in r.Neighbors.Keys)
                if (seen.Add(n)) queue.Enqueue(n);
        return _regions.Values.Where(r => !seen.Contains(r));
    }

    // Provinces that share at least one border with this one.
    public IEnumerable<Province> NeighboringProvinces(Province province) =>
        province.AllTCs()
            .SelectMany(r => r.Neighbors.Keys)
            .Select(r => r.ParentTuath?.Province)
            .Where(p => p != null && p != province)
            .Distinct()!;
}

public record Route(IReadOnlyList<Region> Stops, double Days);

// Result of resolving a typed place name: a region, or several candidates, or a whole province.
public record PlaceLookup(Region? Region, IReadOnlyList<string> Candidates, Province? Province);
