namespace SlackStrategyGame.GameLogic;

public class King : Entity
{
    public string SlackUserId { get; }

    public King(string id, string factionId, Region location, string slackUserId)
        : base(id, EntityType.King, factionId, location)
    {
        SlackUserId = slackUserId;
    }
}
