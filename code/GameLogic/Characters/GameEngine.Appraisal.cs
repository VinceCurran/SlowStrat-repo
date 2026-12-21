using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SlackStrategyGame.GameLogic;

// Finding out what people are really like: in person at the king's seat, or by asking somebody else.
public partial class GameEngine
{
    private static readonly Regex ReportOn = new(@"^(?:report|tell me|write to me|write)\s+(?:back\s+)?(?:on|about)\s+(.+?)[.?!]*$", RegexOptions.IgnoreCase);
    private static readonly Regex ComeToCourt = new(@"^(?:come|return|go)\s+(?:back\s+)?(?:to\s+(?:court|me|my seat|the seat|my court)|home|here)[.!]*$", RegexOptions.IgnoreCase);

    private static readonly Regex GoHome = new(@"\bhome[.!]*$", RegexOptions.IgnoreCase);

    public async Task<string> JudgeAsync(string slackUserId, string name)
    {
        await _gate.WaitAsync();
        try
        {
            var king = FindKingForUser(slackUserId);
            if (king == null) return NotJoined;
            var subject = FindKnown(king, name);
            if (subject == null) return $"You know of nobody called '{name.Trim()}'. See *show court* for your own people.";
            // Whoever is at the king's own seat is there for the king to see, except a rival's spy, who
            // FindKnown would only turn up if they had been reported.
            if (subject.Location != king.Location || subject.March != null || (subject.IsCovert && subject.FactionId != king.FactionId))
                return $"{subject.Id} isn't at your court, so you can't judge them for yourself. Ask someone who knows them: *order [name] to report on {subject.Id}*." +
                    (subject.FactionId == king.FactionId ? $" Or send for them: *order {subject.Id} to come {(subject is Agent ? "home" : "to court")}*." : "");

            var view = await TakeMeasureAsync(king, subject);
            return $"You take the measure of *{subject.Id}*:\n{view}\n_{subject.Sheet.Background}_\n_First impressions can be wrong, and some people are good at hiding what they are. Others may see them differently: order [name] to report on {subject.Id}_";
        }
        finally { _gate.Release(); }
    }

    // The king's own view of someone, kept so that it can be looked up once they have gone.
    private async Task<string> TakeMeasureAsync(King king, Npc subject)
    {
        var view = Appraisal.Describe(subject, king);
        await RememberAsync(king, $"I judged them for myself: {view.Replace("\n", " ")}", subject.Id);
        return view;
    }

    // One of the king's own people, or someone else's whom the king has heard of.
    private Npc? FindKnown(King king, string name) =>
        FindUnitOf(king, name) as Npc
        ?? (MapViewer.Find(_state.Intel.KnownTo(king.FactionId).Where(s => s.SubjectType is not (EntityType.King or EntityType.Army)), name.Trim()) is { } seen
            ? _state.Entities.Get<Npc>(seen.SubjectId) : null);

    // Checks "report on X" when the order is given, and puts X's full name into it.
    // Null for both if the order is about something else.
    private (string? Order, string? Error) ReadReportOn(King king, Entity recipient, string content)
    {
        if (ReportOn.Match(content.Trim()) is not { Success: true } match) return (null, null);
        var name = match.Groups[1].Value;
        if (FindKnown(king, name) is not { } subject) return (null, $"You know of nobody called '{name}'. See *show court* for your own people.");
        if (subject == recipient) return (null, "Nobody is an honest judge of themselves. Ask someone else.");
        return ($"report on {subject.Id}", null);
    }

    // True if the message asked for someone's character, and has been answered.
    private bool AnswerInquiry(Npc npc, Message message)
    {
        if (ReportOn.Match(message.Content.Trim()) is not { Success: true } match
            || _state.Entities.Get(message.SenderId) is not King king || king.FactionId != npc.FactionId) return false;

        var id = match.Groups[1].Value;
        var subject = _state.Entities.Get<Npc>(id);
        var together = subject != null && subject.Location == npc.Location && (!subject.IsCovert || subject.FactionId == npc.FactionId);
        var met = together || npc.Record.Any(r => r.About == id);
        if (subject == null || (!met && subject.FactionId != npc.FactionId))
        {
            Courier.Send(_state, npc, king, king.Location, $"You ask about {id}. I have never met them, so I can't tell you anything worth hearing.", purpose: Purpose.Reply);
            return true;
        }

        Courier.Send(_state, npc, king, king.Location, $"You ask what I make of {id}. {Appraisal.Describe(subject, npc, met)}", purpose: Purpose.Reply);

        // A good friend lets them know that the king has been asking.
        if (npc.Mind.Tie(id) >= 4 && npc.Sheet.Loyalty < 8)
            Courier.Send(_state, npc, subject, Whereabouts(npc, subject), "The king has been asking me what sort of person you are. I spoke well of you, but be careful.", purpose: Purpose.Tipoff);
        return true;
    }
}
