using System;

namespace SlackStrategyGame.GameLogic;

// Fires on a general or lord told to "report": they write back with where they are and who they can see.
public class ReportOrderTrigger : ITrigger
{
    public const string Order = "report";

    public bool CanHandle(GameEvent gameEvent) =>
        gameEvent is MessengerArrivesEvent e &&
        e.Message.Content.Trim().TrimEnd('.').Equals(Order, StringComparison.OrdinalIgnoreCase);

    public void Handle(GameEvent gameEvent, GameState state)
    {
        var arrives = (MessengerArrivesEvent)gameEvent;
        var general = state.Entities.Get<Npc>(arrives.TargetEntityId);
        var issuer = state.Entities.Get(arrives.Message.SenderId);
        if (general == null || issuer?.FactionId != general.FactionId) return;

        FieldReport.Send(state, general, general.March is { } leg
            ? $"I am on the road from {general.Location.Name} to {leg.DestinationRegionName}" +
              (leg.IsLastLeg ? "." : $", bound for {leg.FinalDestinationName}.")
            : $"I am at {general.Location.Name}, {(general.Blockade == null ? "awaiting your orders" : "stopping messengers on the road")}.");
    }
}
