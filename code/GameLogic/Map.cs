using System.Collections.Generic;

namespace SlackStrategyGame.GameLogic;

public class Map
{
    private readonly Dictionary<string, Region> _regions = new();

    public void AddRegion(Region region) => _regions[region.Name] = region;

    public Region? GetRegion(string name) =>
        _regions.TryGetValue(name, out var r) ? r : null;

    // Dijkstra shortest path in game-days between any two regions.
    // Returns null if the destination is unreachable.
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
