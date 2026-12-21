using System;
using System.Threading.Tasks;

namespace SlackStrategyGame.GameLogic;

// What the AI is told. Only what the agent themselves would know, so it has no secrets to let slip.
public record AgentBrief(string AgentId, bool IsSpy, CharacterSheet Sheet, Stance Stance, string Instructions,
    string Ruler, string Host, string HostKingdom, string HostProvince);

// How this particular person would fare at this task: small nudges to the dice (-2 to 2),
// and a line or two in their own voice to open a report with.
public record AgentCounsel(int Insight, int Discretion, string Voice);

// Reads a character sheet and orders. The game plays by its own rules when there isn't one, or it
// can't answer in time (null).
public interface IAgentMind
{
    // neededBy is in real time. An answer after that is ignored.
    Task<AgentCounsel?> ConsiderAsync(AgentBrief brief, DateTime neededBy);
}
