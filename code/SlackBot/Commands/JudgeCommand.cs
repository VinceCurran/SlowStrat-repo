using System.Threading.Tasks;
using SlackStrategyGame.GameLogic;

namespace SlackStrategyGame.SlackBot.Commands;

public class JudgeCommand : ICommand
{
    private readonly GameEngine _game;

    public JudgeCommand(GameEngine game) => _game = game;

    public string Help => "judge [name]  — take the measure of someone who is at your seat. You may be wrong, and good liars hide it\n" +
        "  For a second opinion, or for someone who isn't there: order Fili Dallán to report on Lord Cathal";

    public bool Matches(string text) =>
        text.StartsWith("judge ", System.StringComparison.OrdinalIgnoreCase);

    public Task<string> ExecuteAsync(string userId, string text) =>
        _game.JudgeAsync(userId, text["judge ".Length..].Trim());
}
