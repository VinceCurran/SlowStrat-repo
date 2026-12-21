using System.Collections.Generic;

namespace SlackStrategyGame.GameLogic;

// A physical entity traveling the map carrying a Message.
// Spies may copy the message in passing. Soldiers may take it, which cancels delivery.
public class Messenger : Entity
{
    public Message Payload { get; set; }
    public CharacterSheet Sheet => CharacterSheet.FromId(Id, EntityType.Messenger);
    public string DestinationEntityId { get; }
    public bool IsAlive { get; private set; } = true;

    public Messenger(string id, string factionId, Region origin, Message payload, string destinationEntityId)
        : base(id, EntityType.Messenger, factionId, origin)
    {
        Payload = payload;
        DestinationEntityId = destinationEntityId;
    }

    // Factions whose spies have already copied this message.
    public HashSet<string> CopiedBy { get; } = new();

    // Where the messenger noticed that someone had been at their satchel, if they did.
    public string? TamperedAt { get; set; }

    // Who tried to stop them by force and failed, and where.
    public string? ChasedBy { get; set; }

    // Their ride is over: the message was taken from them.
    public void Kill() => IsAlive = false;
}
