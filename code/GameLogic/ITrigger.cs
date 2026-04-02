namespace SlackStrategyGame.GameLogic;

// Triggers define how an entity reacts to events.
// Each entity holds a list of triggers; when an event fires for that entity,
// all matching triggers are executed and may schedule new events or spawn messengers.
public interface ITrigger
{
    bool CanHandle(GameEvent gameEvent);
    void Handle(GameEvent gameEvent, GameState state);
}
