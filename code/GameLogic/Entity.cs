using System.Collections.Generic;

namespace SlackStrategyGame.GameLogic;

public enum EntityType { King, General, Army, Messenger, Envoy, Spy, Lord }

public abstract class Entity
{
    public string Id { get; }
    public EntityType Type { get; }
    public string FactionId { get; }
    public Region Location { get; set; }
    // The leg of road the unit is on, or null if standing still. Until it reaches
    // the next tricha cét it still counts as being in Location, and can be met there.
    public EntityArrivesEvent? March { get; set; }

    // Set while the unit is under orders to stop messengers by force. It only does so once it gets there.
    public Blockade? Blockade { get; set; }

    // Covert units go unnoticed: nobody who meets them reports them. Spies have to be caught.
    public virtual bool IsCovert => false;

    public List<ITrigger> Triggers { get; } = new();

    protected Entity(string id, EntityType type, string factionId, Region location)
    {
        Id = id;
        Type = type;
        FactionId = factionId;
        Location = location;
    }

    public void HandleEvent(GameEvent gameEvent, GameState state)
    {
        foreach (var trigger in Triggers)
        {
            if (trigger.CanHandle(gameEvent))
                trigger.Handle(gameEvent, state);
        }
    }
}
