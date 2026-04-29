using System.Collections.Generic;

namespace SlackStrategyGame.GameLogic;

public class Region
{
    public string Name { get; }
    public TerrainType Terrain { get; }
    public Tuath? ParentTuath { get; }
    public string? OwnedByFactionId { get; set; }

    public Dictionary<Region, double> Neighbors { get; } = new();

    public Region(string name, TerrainType terrain = TerrainType.Plain, Tuath? parentTuath = null)
    {
        Name = name;
        Terrain = terrain;
        ParentTuath = parentTuath;
    }

    public void AddNeighbor(Region neighbor, double travelDays) =>
        Neighbors[neighbor] = travelDays;

    public double? TravelTimeTo(Region other) =>
        Neighbors.TryGetValue(other, out var days) ? days : null;
}
