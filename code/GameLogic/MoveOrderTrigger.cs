using System;

namespace SlackStrategyGame.GameLogic;

// Fires on a General when they receive a "move to [destination]" message.
// Schedules the march and dispatches an acknowledgement messenger back to the sender.
public class MoveOrderTrigger : ITrigger
{
    public const string Prefix = "move to ";

    public bool CanHandle(GameEvent gameEvent) =>
        gameEvent is MessengerArrivesEvent e &&
        e.Message.Content.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

    public void Handle(GameEvent gameEvent, GameState state)
    {
        var arrives = (MessengerArrivesEvent)gameEvent;
        var general = state.Entities.Get<General>(arrives.TargetEntityId);
        if (general == null) return;

        // Generals only obey their own faction; a rival's letter is ignored.
        var issuer = state.Entities.Get(arrives.Message.SenderId);
        if (issuer == null || issuer.FactionId != general.FactionId) return;

        // Orders are checked and given the full place name when dispatched; the lookup here also
        // covers orders written before that check existed.
        var destRegion = state.Map.ResolveRegion(arrives.Message.Content[Prefix.Length..].Trim()).Region;
        if (destRegion == null) return;
        var destination = destRegion.Name;

        // Schedule the march
        var marchDays = state.Map.ShortestTravelTime(general.Location, destRegion) ?? 1.0;
        state.Scheduler.Schedule(
            new EntityArrivesEvent(general.Id, destination, state.Clock.After(marchDays)));

        // Dispatch acknowledgement back to the sender
        var sender = state.Entities.Get(arrives.Message.SenderId);
        if (sender == null) return;

        var ackContent = $"{general.Id} is marching to {destination}, arriving in {marchDays:F1} game-days";
        SpawnMessenger(state, general, sender.Id, ackContent);
    }

    private static void SpawnMessenger(GameState state, Entity from, string toId, string content)
    {
        var recipient = state.Entities.Get(toId);
        if (recipient == null) return;

        var travelDays = state.Map.ShortestTravelTime(from.Location, recipient.Location) ?? 1.0;
        var message = new Message(from.Id, toId, content, state.Clock.Now);
        var messenger = new Messenger(
            Guid.NewGuid().ToString(),
            from.FactionId,
            from.Location,
            message,
            toId
        );

        state.Entities.Register(messenger);
        state.Scheduler.Schedule(
            new MessengerArrivesEvent(toId, messenger.Id, message, state.Clock.After(travelDays)));
    }
}
