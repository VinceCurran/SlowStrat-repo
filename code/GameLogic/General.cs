namespace SlackStrategyGame.GameLogic;

public class General : Npc
{
    public General(string id, string factionId, Region location, CharacterSheet? sheet = null)
        : base(id, EntityType.General, factionId, location, sheet ?? CharacterSheet.FromId(id, EntityType.General))
    {
        Triggers.Add(new MoveOrderTrigger());
        Triggers.Add(new ReportOrderTrigger());
    }
}
