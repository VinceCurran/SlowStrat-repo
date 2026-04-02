namespace SlackStrategyGame.GameLogic;

public class Army : Entity
{
    public int Size { get; set; }

    public Army(string id, string factionId, Region location, int size)
        : base(id, EntityType.Army, factionId, location)
    {
        Size = size;
    }
}
