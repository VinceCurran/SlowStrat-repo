using System;
using System.Collections.Generic;

namespace SlackStrategyGame.GameLogic;

public static class Courier
{
    // Puts a messenger on the road to where the recipient is believed to be. If they have moved on
    // by then, GameEngine sends the messenger after them. Returns the days to that first place.
    public static double Send(GameState state, Entity from, Entity to, Region believedAt, string content,
        IReadOnlyList<Sighting>? report = null)
    {
        var days = state.Map.ShortestTravelTime(from.Location, believedAt) ?? 1.0;
        var message = new Message(from.Id, to.Id, content, state.Clock.Now, report: report);
        var messenger = new Messenger(Guid.NewGuid().ToString(), from.FactionId, from.Location, message, to.Id);

        state.Entities.Spawn(messenger);
        state.Scheduler.Schedule(new MessengerArrivesEvent(
            to.Id, messenger.Id, message, state.Clock.After(days), regionName: believedAt.Name));
        return days;
    }
}
