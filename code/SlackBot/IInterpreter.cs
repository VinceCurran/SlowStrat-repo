using System.Collections.Generic;
using System.Threading.Tasks;

namespace SlackStrategyGame.SlackBot;

// What a player's own words came to: commands to carry out, or something to say back to them, such as
// a question about what they meant.
public record Reading(IReadOnlyList<string> Commands, string Reply);

// Turns plain English into commands. Null when it can't.
public interface IInterpreter
{
    // manual: the commands and the map. known: what this player knows. soFar: what was just said, if anything.
    Task<Reading?> ReadAsync(string manual, string known, string soFar, string message);
}
