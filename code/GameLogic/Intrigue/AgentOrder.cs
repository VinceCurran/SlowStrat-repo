using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SlackStrategyGame.GameLogic;

// A ruler's words to an envoy or spy, understood. Read once when the order is given, so mistakes are
// caught at once, and again by the agent when the messenger arrives.
public record AgentOrder(bool ReportOnly, King? Host, Stance Stance, Region? Place = null)
{
    public const string Usage =
        "Tell them where to go and how to behave, e.g. *go to King Niall and listen*. " +
        "The ways to behave are *courtly* (a fili only), *listen*, *probe* and *spy*, from safest to boldest. " +
        "A spy can also be *embedded in [settlement]* to intercept messengers there, or *root out spies* at home. Or say *come home*, or *report*.";

    private static readonly (Stance Stance, string[] Words)[] Manners =
    [
        (Stance.Spy, ["spy", "spying", "steal", "infiltrate", "intercept", "intercepting"]),
        (Stance.Probe, ["probe", "probing", "question", "pry", "ask"]),
        (Stance.Listen, ["listen", "listening", "watch", "observe"]),
        (Stance.Courtly, ["courtly", "courteous", "courtesy", "polite", "praise", "befriend"])
    ];

    private static readonly Regex Travel = new(@"\b(?:(?:go|travel|ride|move|sail|walk|return|head)(?: back)? to|visit|spy on|listen to|look in on|(?:embed|settle|hide|live|stay)(?: yourself)? (?:at|in)|embedded (?:at|in)|intercept (?:(?:all |any )?(?:messengers|messages|letters) )?(?:at|in))\s+(?:the )?(?:(?:court|seat|castle|hall|house) of )?");
    private static readonly Regex Homeward = new(@"\b(?:(?:come|go|return|travel|ride|head)(?: back)? home|come back|guard|(?:hunt|root out|find|catch)(?: (?:the|any|all|enemy|their))* spies|counter ?intelligence)\b");
    private static readonly Regex Negated = new(@"\b(?:not|never|no|without|dont|avoid|nor)(?: \w+)?$");

    // postedTo and currentStance fill in what the words leave out ("listen" on its own). When a ruler
    // gives the order these must be what the ruler believes, so a refusal can't reveal more.
    public static (AgentOrder? Order, string? Error) Read(GameState state, Agent agent, string text,
        string? postedTo, Stance currentStance)
    {
        // Lower case, no accents, single spaces, no punctuation.
        var words = Clean(text);
        if (words == ReportOrderTrigger.Order) return (new AgentOrder(true, null, currentStance), null);

        King? host = null;
        Region? place = null;
        var travels = Travel.Matches(words);
        if (travels.Count > 0)
        {
            // "Niall's court" has lost its apostrophe by now, hence the "s".
            var goal = travels.Select(t => words[(t.Index + t.Length)..] + " ")
                .Select(rest => state.Entities.AllOf<King>()
                    .SelectMany(k => NamesOf(k).Select(n => (King: (King?)k, Place: k.Location, Name: n)))
                    .Concat(state.Map.AllRegions.Select(r => (King: (King?)null, Place: r, Name: Clean(r.Name))))
                    .Concat(state.Map.AllTuatha.Select(t => (King: (King?)null, Place: Map.SeatOf(t), Name: Clean(t.Name))))
                    .Where(x => rest.StartsWith(x.Name + " ") || rest.StartsWith(x.Name + "s "))
                    .OrderByDescending(x => x.Name.Length).ThenBy(x => x.King == null)
                    .FirstOrDefault())
                .FirstOrDefault(x => x.Place != null);
            place = goal.Place;
            host = goal.King ?? state.Entities.AllOf<King>().FirstOrDefault(k => k.Location == place);
            if (place == null)
                return (null, "I don't know that ruler or place. Name a ruler from *show rulers*, e.g. *go to King Niall and listen*, or a tuath, e.g. *embed in Uí Maine*.");
        }

        if (host?.FactionId == agent.FactionId || (host == null && Homeward.IsMatch(words)))
            return (new AgentOrder(false, null, Stance.Home), null);

        if (place != null && host == null)
        {
            if (!agent.IsSpy) return (null, $"No ruler sits at {place.Name}. A fili needs a court to visit, but a spy could be embedded there.");
            // Spies need people to hide among, so open country won't do.
            if (place.ParentTuath is { } tuath && Map.SeatOf(tuath) is var town && town != place)
                return (null, $"{place.Name} is open country, with nobody to hide among. The settlement in {tuath.Name} is {town.Name}: *embed in {town.Name}*.");
            return (new AgentOrder(false, null, Stance.Embedded, place), null);
        }

        var stance = FindManner(words, host);
        if (stance == Stance.Courtly && agent.IsSpy)
            return (null, "A spy has no place at the high table. Tell them to *listen*, *probe* or *spy*.");

        if (host == null)
        {
            if (stance == null) return (null, "I don't understand that order. " + Usage);
            if (postedTo == null || state.KingOf(postedTo) is not { } current)
                return (null, $"{agent.Id} isn't posted to any court. " + Usage);
            host = current;
        }

        return (new AgentOrder(false, host, stance
            ?? (postedTo == host.FactionId ? currentStance : agent.IsSpy ? Stance.Spy : Stance.Courtly)), null);
    }

    // The boldest manner asked for, unless the words rule it out ("do not spy").
    private static Stance? FindManner(string words, King? host)
    {
        // A ruler or kingdom's name shouldn't be mistaken for an instruction.
        if (host != null)
            foreach (var name in NamesOf(host).OrderByDescending(n => n.Length))
                words = Regex.Replace(words, $@"\b{Regex.Escape(name)}\b", "-");

        foreach (var (stance, terms) in Manners)
            foreach (Match m in Regex.Matches(words, $@"\b(?:{string.Join("|", terms)})\b"))
                if (!Negated.IsMatch(words[..m.Index].TrimEnd())) return stance;
        return null;
    }

    internal static string Clean(string s) =>
        Regex.Replace(Map.Normalize(s).Replace("'", "").Replace("’", ""), @"[^\p{L}\p{N}]+", " ").Trim();

    internal static IEnumerable<string> NamesOf(King king)
    {
        yield return Clean(king.Id);
        yield return Clean(king.FactionId);
        yield return Clean(king.Location.Name);
        if (king.Id.Split(' ', 2) is [_, var bare]) yield return Clean(bare);
    }

    public string Describe() => ReportOnly ? "report" : Place != null ? $"live unseen in {Place.Name} and intercept messengers" : Host == null ? "come home" :
        $"go to {Host.Id}'s seat at {Host.Location.Name} and " + Stance switch
        {
            Stance.Courtly => "keep to courtly business",
            Stance.Listen => "listen",
            Stance.Probe => "ask questions",
            _ => "spy"
        };
}
