using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SlackStrategyGame.GameLogic;

// Something a character could do today. The rules decide what is on the list.
public record NpcOption(string Id, string Description);

// What the AI is told: only what the character knows, so it has no secrets to let slip.
// Answering is a ruler's letter that needs a reply, and then there are no options.
public record NpcBrief(string Name, string Role, CharacterSheet Sheet, IReadOnlyList<string> Situation,
    IReadOnlyList<string> Record, IReadOnlyList<NpcOption> Options, string? Answering = null);

// What the character chooses, the letter they write if it calls for one, and how they feel about
// their ruler today (-2 to 2).
public record NpcCounsel(string Choice, string Letter, int Feeling);

// Decides what a character does. Without one, or when it can't answer in time (null), the choice is
// a roll of the dice weighted by personality.
public interface INpcMind
{
    // neededBy is in real time. An answer after that is ignored.
    Task<NpcCounsel?> DecideAsync(NpcBrief brief, DateTime neededBy);
}
