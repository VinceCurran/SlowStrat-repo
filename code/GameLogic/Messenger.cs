using System.Collections.Generic;

namespace SlackStrategyGame.GameLogic;

// A physical entity traveling the map carrying a Message.
// Can be intercepted or killed, which cancels delivery.
public class Messenger : Entity
{
    public Message Payload { get; set; }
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

    public void Kill() => IsAlive = false;
}
