namespace SlackStrategyGame.GameLogic;

// Units move one tricha cét at a time, so they can meet others along the road.
public static class March
{
    // Starts or redirects a march. A unit already on the road finishes its current leg first.
    // Returns the game-days until arrival (0 if already there).
    public static double Begin(GameState state, Entity unit, Region destination)
    {
        if (unit.March is { } leg && state.Map.GetRegion(leg.DestinationRegionName) is { } next)
        {
            state.Scheduler.Cancel(leg);
            Schedule(state, new EntityArrivesEvent(unit.Id, next.Name, leg.ScheduledTime, finalDestinationName: destination.Name), unit);
            return state.Clock.DaysBetween(state.Clock.Now, leg.ScheduledTime)
                 + (state.Map.ShortestTravelTime(next, destination) ?? 0);
        }
        return ScheduleNextLeg(state, unit, destination);
    }

    // Sends a unit standing in a region along the next stretch of road to its destination.
    public static double ScheduleNextLeg(GameState state, Entity unit, Region destination)
    {
        var route = state.Map.ShortestPath(unit.Location, destination);
        if (route == null || route.Stops.Count < 2) return 0;

        var next = route.Stops[1];
        Schedule(state, new EntityArrivesEvent(unit.Id, next.Name,
            state.Clock.After(unit.Location.TravelTimeTo(next)!.Value), finalDestinationName: destination.Name), unit);
        return route.Days;
    }

    private static void Schedule(GameState state, EntityArrivesEvent leg, Entity unit)
    {
        unit.March = leg;
        state.Scheduler.Schedule(leg);
    }
}
