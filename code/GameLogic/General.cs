namespace SlackStrategyGame.GameLogic;

public class General : Entity
{
    public General(string id, string factionId, Region location)
        : base(id, EntityType.General, factionId, location)
    {
        Triggers.Add(new MoveOrderTrigger());
        Triggers.Add(new ReportOrderTrigger());
    }
}
