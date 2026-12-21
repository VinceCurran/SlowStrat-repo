using System;
using System.Collections.Generic;
using System.Linq;

namespace SlackStrategyGame.GameLogic;

public class GameState
{
    public Map Map { get; }
    public EntityRegistry Entities { get; } = new();
    public EventScheduler Scheduler { get; } = new();
    public GameClock Clock { get; }

    // What each ruler knows. Anything shown to a player comes from here, not from Entities.
    public Intelligence Intel { get; } = new();

    public Treasuries Silver { get; }

    // Overthrown kings, and who took their place. Messengers still riding to them find the new ruler.
    public Dictionary<string, string> Deposed { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Entity? Addressee(string id)
    {
        while (Entities.Get(id) == null && Deposed.TryGetValue(id, out var successor)) id = successor;
        return Entities.Get(id);
    }

    public King? KingOf(string factionId) =>
        Entities.AllOf<King>().FirstOrDefault(k => k.FactionId == factionId);

    public GameState(Map map, GameClock clock)
    {
        Map = map;
        Clock = clock;
        Silver = new Treasuries(this);
    }
}
