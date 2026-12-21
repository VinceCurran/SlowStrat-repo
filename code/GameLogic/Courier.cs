using System;
using System.Collections.Generic;

namespace SlackStrategyGame.GameLogic;

public static class Courier
{
    // Puts a messenger on the road to where the recipient is believed to be. If they have moved on
    // by then, GameEngine sends the messenger after them. Returns the days to that first place.
    public static double Send(GameState state, Entity from, Entity to, Region believedAt, string content,
        IReadOnlyList<Sighting>? report = null, IReadOnlyList<string>? lineage = null,
        Purpose purpose = Purpose.None, double silver = 0)
    {
        var days = state.Map.ShortestTravelTime(from.Location, believedAt) ?? 1.0;
        var message = new Message(from.Id, to.Id, content, state.Clock.Now, report: report, lineage: lineage, purpose: purpose, silver: silver);
        var messenger = new Messenger(Guid.NewGuid().ToString(), from.FactionId, from.Location, message, to.Id);

        state.Entities.Spawn(messenger);
        state.Scheduler.Schedule(new MessengerArrivesEvent(
            to.Id, messenger.Id, message, state.Clock.After(days), regionName: believedAt.Name));
        // A word across the hall can't be intercepted. Anything carried on the road can, from the start.
        if (from.Location != believedAt)
            state.Scheduler.Schedule(new MessengerPassesEvent(messenger.Id, from.Location.Name, believedAt.Name, state.Clock.Now));
        return days;
    }

    // The next place on the messenger's road, where a spy or soldiers may be waiting.
    public static void RideOn(GameState state, string messengerId, Region at, Region toward)
    {
        var route = state.Map.ShortestPath(at, toward);
        if (route == null || route.Stops.Count < 2) return;
        var next = route.Stops[1];
        var when = state.Clock.After(at.TravelTimeTo(next)!.Value);
        // At the end of the road, someone waiting there gets their chance just before delivery.
        if (next == toward) when -= TimeSpan.FromMilliseconds(1);
        state.Scheduler.Schedule(new MessengerPassesEvent(messengerId, next.Name, toward.Name, when));
    }
}
