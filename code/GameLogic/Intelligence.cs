using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace SlackStrategyGame.GameLogic;

// Where someone was at a moment in time. HeadingTo is set if they were on the move: for your own
// units the march's destination, for others only the next place along the road they took.
public record Sighting(
    string SubjectId,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] EntityType SubjectType,
    string FactionId,
    string RegionName,
    DateTime SeenAt,
    string? HeadingTo = null,
    int Size = 0,
    string? ReportedBy = null);

// What each ruler knows, as opposed to what is true. Players are only ever shown this: the last
// known whereabouts of each unit, theirs or a rival's. Real positions stay in EntityRegistry.
public class Intelligence
{
    private readonly Dictionary<string, Dictionary<string, Sighting>> _byFaction = new();

    // News can arrive out of order, so an older sighting never replaces a newer one.
    public void Record(string factionId, IEnumerable<Sighting> sightings)
    {
        if (!_byFaction.TryGetValue(factionId, out var known))
            _byFaction[factionId] = known = new();
        foreach (var s in sightings)
            if (!known.TryGetValue(s.SubjectId, out var old) || s.SeenAt >= old.SeenAt)
                known[s.SubjectId] = s;
    }

    // For someone who has left the ruler's service for good.
    public void Forget(string factionId, string subjectId)
    {
        if (_byFaction.TryGetValue(factionId, out var known)) known.Remove(subjectId);
    }

    public Sighting? LastKnown(string factionId, string subjectId) =>
        _byFaction.TryGetValue(factionId, out var known) ? known.GetValueOrDefault(subjectId) : null;

    public IEnumerable<Sighting> KnownTo(string factionId) =>
        _byFaction.TryGetValue(factionId, out var known) ? known.Values : Enumerable.Empty<Sighting>();
}
