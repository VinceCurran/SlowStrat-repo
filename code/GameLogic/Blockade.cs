using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SlackStrategyGame.GameLogic;

// A unit's standing order to stop messengers by force in one place. Against lists the factions whose
// messengers they stop; empty means everyone's but their own.
public record Blockade(string RegionName, IReadOnlyList<string> Against);

// A ruler's words to a general or army about the roads, understood. Place is null for "where you are",
// and Lift means let messengers pass again.
public record BlockadeOrder(bool Lift, Region? Place, IReadOnlyList<King> Against)
{
    private const string Riders = "(?:messengers?|messages?|letters?|riders?)";
    private static readonly Regex Start = new($@"\b(?:intercept|stop|seize|capture|catch|waylay|ambush|rob|take|block|let|allow)\b.*\b{Riders}\b|\bblock\b.*\broads?\b");
    private static readonly Regex End = new($@"\b(?:stop|cease|quit|no more|not|dont|never) (?:intercept|stopp|seiz|captur|catch|waylay|ambush|robb?|tak|block)\w*\b|(?<!\b(?:not|dont|never) )\b(?:let|allow)\b(?! no\b).*\b{Riders}\b|\bopen the roads?\b|\bstand down\b");
    private static readonly Regex At = new(@"^(.*?)\s(?:at|in|near)\s+(.+)$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
    private static readonly Regex Selective = new($@"\b(?:from|of|for|to|between|king|queen|except|but|unless|not)\b|\S+s {Riders}\b");

    // Null and no error means the words aren't about messengers at all.
    public static (BlockadeOrder? Order, string? Error) Read(GameState state, string factionId, string text)
    {
        var words = AgentOrder.Clean(text);
        if (End.IsMatch(words)) return (new BlockadeOrder(true, null, []), null);
        if (!Start.IsMatch(words)) return (null, null);

        Region? place = null;
        if (At.Match(text.Trim()) is { Success: true } at)
        {
            var name = at.Groups[2].Value.Trim().TrimEnd('.', '!');
            var lookup = state.Map.ResolveRegion(name);
            if (lookup.Region == null) return (null, Map.DescribeFailure(name, lookup));
            place = lookup.Region;
            words = AgentOrder.Clean(at.Groups[1].Value);
        }

        // Stopping the wrong ruler's messengers could start a war, so never guess whose were meant.
        var rest = words;
        var against = new List<King>();
        foreach (var (king, name) in state.Entities.AllOf<King>().Where(k => k.FactionId != factionId)
                     .SelectMany(k => AgentOrder.NamesOf(k).Select(n => (k, n))).OrderByDescending(x => x.n.Length))
        {
            // "Niall's messengers" has lost its apostrophe by now, hence the "s".
            var named = new Regex($@"\b(?:(?:from|of) )?{Regex.Escape(name)}s?\b");
            if (!named.IsMatch(rest)) continue;
            rest = named.Replace(rest, "-");
            if (!against.Contains(king)) against.Add(king);
        }
        if (Selective.IsMatch(rest))
            return (null, "I can't tell whose messengers you mean. Say *intercept messengers at [place]* to stop everyone's, " +
                "or *intercept messengers from [ruler] at [place]* to stop only the messengers of rulers you name.");
        return (new BlockadeOrder(false, place, against), null);
    }

    // Plain words that Read understands the same way, to send with the messenger.
    public string Describe() => Lift ? "let messengers pass"
        : "intercept messengers" +
          (Against.Count == 0 ? "" : $" from {string.Join(" and ", Against.Select(k => k.Id))}") +
          (Place == null ? "" : $" at {Place.Name}");
}
