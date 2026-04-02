namespace SlackStrategyGame.GameLogic;

// A physical entity traveling the map carrying a Message.
// Can be intercepted or killed, which cancels delivery.
public class Messenger : Entity
{
    public Message Payload { get; }
    public string DestinationEntityId { get; }
    public bool IsAlive { get; private set; } = true;

    public Messenger(string id, string factionId, Region origin, Message payload, string destinationEntityId)
        : base(id, EntityType.Messenger, factionId, origin)
    {
        Payload = payload;
        DestinationEntityId = destinationEntityId;
    }

    public void Kill() => IsAlive = false;
}
