namespace SlackStrategyGame.GameLogic;

public static class MapLoader
{
    public static Map Load()
    {
        var map = new Map();

        var berlin = new Region("Berlin");
        var prague = new Region("Prague");

        // Travel times in game-days (set both directions explicitly to allow asymmetry later)
        berlin.AddNeighbor(prague, 3.0);
        prague.AddNeighbor(berlin, 3.0);

        map.AddRegion(berlin);
        map.AddRegion(prague);

        return map;
    }
}
