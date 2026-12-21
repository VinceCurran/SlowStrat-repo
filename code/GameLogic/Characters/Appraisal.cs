using System;
using System.Collections.Generic;
using System.Linq;

namespace SlackStrategyGame.GameLogic;

// What one person makes of another. Nobody but the rules and the AI sees a true character sheet:
// a sharp judge gets close, a guileful subject shows them what they want to see, and friends and
// fellow plotters shade the truth.
public static class Appraisal
{
    // How good a judge of people a king is. A player's own judgment goes on top.
    private const int KingsEye = 5;

    // The same judge always comes to the same view of the same person's nature, so asking again
    // doesn't average the mistakes away. Asking somebody else does help. Their mood is read afresh.
    public static string Describe(Npc subject, Npc judge, bool knowsThemWell = true)
    {
        var s = subject.Sheet;
        var eye = judge is King { IsPlayer: true } ? KingsEye : judge.Sheet.Intelligence;
        var dice = new Random(Seed(judge.Id + "|" + subject.Id));

        // How far off each guess can be, and how much of the mask holds.
        var spread = Math.Clamp(1.5 + (s.Guile - eye) * 0.4 + (knowsThemWell ? 0 : 1.5), 0.5, 5);
        var mask = Math.Clamp((s.Guile - eye) * 0.7 + 1, 0, 5);
        var accomplice = subject.Mind.Plot != null && judge.Mind.Plot == subject.Mind.Plot;
        var kindness = accomplice ? 4 : judge is King ? 0 : judge.Mind.Tie(subject.Id) * 0.4;

        string See(string name, int truth, double shown) =>
            $"{name} {Grade(truth + shown + (dice.NextDouble() * 2 - 1) * spread)}";

        var traits = new[]
        {
            See("Charisma", s.Charisma, kindness * 0.5),
            See("Guile", s.Guile, -mask - kindness * 0.5), // the best liars seem honest
            See("Intelligence", s.Intelligence, kindness * 0.5),
            See("Loyalty", s.Loyalty, mask + kindness),
            See("Ambition", s.Ambition, -mask - kindness),
            See("Initiative", s.Initiative, 0)
        };

        // Someone who hides well shows a temperament that isn't theirs.
        var fooled = mask > 0 && dice.NextDouble() * 6 < mask;
        var nature = fooled ? CharacterSheet.Disguise(s, dice) : s.Personality;

        var mood = subject.Mind.Favour + (mask + kindness) * 8;
        var heart = mood >= 60 ? "They seem content with their king."
            : mood >= 40 ? "They do their duty, without much warmth."
            : mood >= 25 ? "They are unhappy with their king, and not hiding it well."
            : "They speak of their king with contempt.";

        return $"{string.Join(", ", traits)}.\n{nature} {heart}" + (knowsThemWell ? "" : " But I hardly know them.");
    }

    private static string Grade(double x) => x switch
    {
        < 2.5 => "very low",
        < 4.5 => "low",
        < 6.5 => "middling",
        < 8.5 => "high",
        _ => "very high"
    };

    private static int Seed(string text)
    {
        var seed = 17;
        foreach (var c in text) seed = unchecked(seed * 31 + c);
        return seed;
    }
}
