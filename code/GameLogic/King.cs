using System;

namespace SlackStrategyGame.GameLogic;

public class King : Npc
{
    // In place of a Slack user, for a rebel leader who took the throne.
    public const string Usurper = "NPC";

    public string SlackUserId { get; }
    public bool IsPlayer => SlackUserId is not (Usurper or GameEngine.NoPlayer or "");
    public override bool HasOwnWill => SlackUserId == Usurper;

    // When the ruler last gave an order, sent a letter or did anything else their people would hear of.
    public DateTime? LastActed { get; set; }

    public King(string id, string factionId, Region location, string slackUserId, CharacterSheet? sheet = null)
        : base(id, EntityType.King, factionId, location, sheet ?? CharacterSheet.FromId(id, EntityType.King))
    {
        SlackUserId = slackUserId;
    }
}
