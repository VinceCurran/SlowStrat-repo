namespace SlackStrategyGame.GameLogic;

public class GameState
{
    public Map Map { get; }
    public EntityRegistry Entities { get; } = new();
    public EventScheduler Scheduler { get; } = new();
    public GameClock Clock { get; }

    public GameState(Map map, GameClock clock)
    {
        Map = map;
        Clock = clock;
    }
}
