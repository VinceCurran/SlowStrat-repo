using System.Collections.Generic;
using System.Linq;

namespace SlackStrategyGame.GameLogic;

// What people on the spot see, and how a unit writes home about it.
public static class FieldReport
{
    // Everyone else in the unit's tricha cét. Messengers and spies slip by unnoticed.
    public static List<Entity> Company(GameState state, Entity unit) =>
        state.Entities.All()
            .Where(e => e != unit && e is not Messenger && !e.IsCovert && e.Location == unit.Location)
            .OrderBy(e => e.Type).ThenBy(e => e.Id)
            .ToList();

    public static Sighting See(GameState state, Entity subject, Entity observer) => new(
        subject.Id, subject.Type, subject.FactionId, subject.Location.Name, state.Clock.Now,
        HeadingTo: subject.FactionId == observer.FactionId
            ? subject.March?.FinalDestinationName ?? subject.March?.DestinationRegionName
            : subject.March?.DestinationRegionName,
        Size: subject is Army a ? a.Size : 0,
        ReportedBy: observer.Id);

    // A messenger to the unit's own ruler: the headline, then who else is there. If the headline is
    // already about someone, pass them as "about" so they aren't listed twice.
    public static void Send(GameState state, Entity unit, string headline, Entity? about = null)
    {
        var king = state.KingOf(unit.FactionId);
        if (king == null) return;

        var company = Company(state, unit).Where(e => e != king).ToList();
        var rivals = company.Where(e => e.FactionId != unit.FactionId).ToList();
        var friends = company.Except(rivals).ToList();

        var content = headline;
        if (friends.Count > 0) content += $"\nWith me: {string.Join(", ", friends.Select(f => f.Id))}.";
        var others = rivals.Where(e => e != about).ToList();
        if (others.Count > 0) content += $"\nI see here: {string.Join("; ", others.Select(Describe))}.";
        else if (about == null) content += "\nNo sign of any rival here.";

        var sightings = company.Prepend(unit).Select(e => See(state, e, unit)).ToList();
        Courier.Send(state, unit, king, king.Location, content, sightings);
    }

    // As a stranger sees them: who they serve, their strength, and the road they're taking.
    public static string Describe(Entity e) =>
        $"{e.Id} of {e.FactionId}" +
        (e is Army a ? $", {a.Size} strong" : "") +
        (e.March != null ? $" (on the road to {e.March.DestinationRegionName})" : "");
}
