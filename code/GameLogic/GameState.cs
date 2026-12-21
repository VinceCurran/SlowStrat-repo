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

    public King? KingOf(string factionId) =>
        Entities.AllOf<King>().FirstOrDefault(k => k.FactionId == factionId);

    public GameState(Map map, GameClock clock)
    {
        Map = map;
        Clock = clock;
        Silver = new Treasuries(this);
    }
}
