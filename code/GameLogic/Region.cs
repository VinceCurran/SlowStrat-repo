using System.Collections.Generic;

namespace SlackStrategyGame.GameLogic;

public class Region
{
    public string Name { get; }

    // Neighbor region -> travel time in game-days (one-way; set both directions explicitly in MapLoader)
    public Dictionary<Region, double> Neighbors { get; } = new();

    public Region(string name) => Name = name;

    public void AddNeighbor(Region neighbor, double travelDays) =>
        Neighbors[neighbor] = travelDays;

    public double? TravelTimeTo(Region other) =>
        Neighbors.TryGetValue(other, out var days) ? days : null;
}
