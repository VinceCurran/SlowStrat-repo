using System.Collections.Generic;
using System.Linq;

namespace SlackStrategyGame.GameLogic;

public class Province
{
    public string Name { get; }
    public string Abbrev { get; }
    public int GridRow { get; }
    public int GridCol { get; }
    public TerrainType Terrain { get; }
    public List<Tuath> Tuatha { get; } = new();

    public Province(string name, string abbrev, int gridRow, int gridCol, TerrainType terrain)
    {
        Name = name;
        Abbrev = abbrev;
        GridRow = gridRow;
        GridCol = gridCol;
        Terrain = terrain;
    }

    public IEnumerable<Region> AllTCs() => Tuatha.SelectMany(t => t.TrichaCeata);

    public string? OwnerFactionId
    {
        get
        {
            var all = AllTCs().ToList();
            if (all.Count == 0) return null;
            var first = all[0].OwnedByFactionId;
            return all.All(tc => tc.OwnedByFactionId == first) ? first : null;
        }
    }
}
