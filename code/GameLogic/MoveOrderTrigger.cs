using System;

namespace SlackStrategyGame.GameLogic;

// Fires on a general or lord when they receive a "move to [destination]" message.
// Starts the march and reports back to the king.
public class MoveOrderTrigger : ITrigger
{
    public const string Prefix = "move to ";

    public bool CanHandle(GameEvent gameEvent) =>
        gameEvent is MessengerArrivesEvent e &&
        e.Message.Content.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

    public void Handle(GameEvent gameEvent, GameState state)
    {
        var arrives = (MessengerArrivesEvent)gameEvent;
        var general = state.Entities.Get<Npc>(arrives.TargetEntityId);
        if (general == null) return;

        // They only obey their own faction; a rival's letter is ignored.
        var issuer = state.Entities.Get(arrives.Message.SenderId);
        if (issuer == null || issuer.FactionId != general.FactionId) return;

        // Orders are checked and given the full place name when dispatched; the lookup here also
        // covers orders written before that check existed.
        var destRegion = state.Map.ResolveRegion(arrives.Message.Content[Prefix.Length..].Trim()).Region;
        if (destRegion == null) return;

        var days = March.Begin(state, general, destRegion);

        FieldReport.Send(state, general, general.March == null
            ? $"I am already at {destRegion.Name}."
            : $"I am marching to {destRegion.Name}, arriving in {days:F1} game-days.");
    }
}
