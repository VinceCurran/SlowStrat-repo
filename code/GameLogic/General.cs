namespace SlackStrategyGame.GameLogic;

public class General : Entity
{
    public CharacterSheet Sheet { get; }

    public General(string id, string factionId, Region location, CharacterSheet? sheet = null)
        : base(id, EntityType.General, factionId, location)
    {
        Sheet = sheet ?? CharacterSheet.FromId(id, EntityType.General);
        Triggers.Add(new MoveOrderTrigger());
        Triggers.Add(new ReportOrderTrigger());
    }
}
