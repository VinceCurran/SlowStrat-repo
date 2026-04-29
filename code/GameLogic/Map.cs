using System.Collections.Generic;
using System.Linq;

namespace SlackStrategyGame.GameLogic;

public class Map
{
    private readonly Dictionary<string, Region>   _regions   = new(System.StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Province> _provinces = new(System.StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Tuath>    _tuatha    = new(System.StringComparer.OrdinalIgnoreCase);

    public IEnumerable<Province> AllProvinces => _provinces.Values;
    public IEnumerable<Tuath>    AllTuatha    => _tuatha.Values;

    public void AddRegion(Region region)     => _regions[region.Name]     = region;
    public void AddProvince(Province p)      => _provinces[p.Name]        = p;
    public void AddTuath(Tuath t)            => _tuatha[t.Name]           = t;

    public Region?   GetRegion(string name)  => _regions.TryGetValue(name,   out var r) ? r : null;
    public Province? GetProvince(string name)=> _provinces.TryGetValue(name, out var p) ? p : null;
    public Tuath?    GetTuath(string name)   => _tuatha.TryGetValue(name,    out var t) ? t : null;

    public Province? FindProvince(string partial) =>
        _provinces.Values.FirstOrDefault(p =>
            p.Name.Contains(partial, System.StringComparison.OrdinalIgnoreCase) ||
            p.Abbrev.Equals(partial, System.StringComparison.OrdinalIgnoreCase));

    public Tuath? FindTuath(string partial) =>
        _tuatha.Values.FirstOrDefault(t =>
            t.Name.Contains(partial, System.StringComparison.OrdinalIgnoreCase));

    // Dijkstra shortest path in game-days between any two regions.
    public double? ShortestTravelTime(Region from, Region to)
    {
        if (from == to) return 0;

        var dist = new Dictionary<Region, double> { [from] = 0 };
        var pq = new PriorityQueue<Region, double>();
        pq.Enqueue(from, 0);

        while (pq.TryDequeue(out var current, out var currentDist))
        {
            if (current == to) return currentDist;
            if (currentDist > dist.GetValueOrDefault(current, double.MaxValue)) continue;

            foreach (var (neighbor, travelDays) in current.Neighbors)
            {
                var newDist = currentDist + travelDays;
                if (newDist < dist.GetValueOrDefault(neighbor, double.MaxValue))
                {
                    dist[neighbor] = newDist;
                    pq.Enqueue(neighbor, newDist);
                }
            }
        }

        return null;
    }
}
