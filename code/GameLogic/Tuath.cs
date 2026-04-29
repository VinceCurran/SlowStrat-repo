using System.Collections.Generic;
using System.Linq;

namespace SlackStrategyGame.GameLogic;

public class Tuath
{
    public string Name { get; }
    public Province Province { get; }
    public List<Region> TrichaCeata { get; } = new();

    public Tuath(string name, Province province)
    {
        Name = name;
        Province = province;
        province.Tuatha.Add(this);
    }

    public string? OwnerFactionId
    {
        get
        {
            if (TrichaCeata.Count == 0) return null;
            var first = TrichaCeata[0].OwnedByFactionId;
            return TrichaCeata.All(tc => tc.OwnedByFactionId == first) ? first : null;
        }
    }
}
