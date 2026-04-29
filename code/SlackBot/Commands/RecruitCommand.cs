using System.Threading.Tasks;
using SlackStrategyGame.GameLogic;

namespace SlackStrategyGame.SlackBot.Commands;

public class RecruitCommand : ICommand
{
    private readonly GameEngine _game;

    public RecruitCommand(GameEngine game) => _game = game;

    public string Help => "recruit general [name]  — raise your general\n  e.g. recruit general Aodh";

    public bool Matches(string text) =>
        text.StartsWith("recruit", System.StringComparison.OrdinalIgnoreCase);

    public async Task<string> ExecuteAsync(string userId, string text)
    {
        var sub = text.Trim();
        if (sub.StartsWith("recruit", System.StringComparison.OrdinalIgnoreCase))
            sub = sub.Substring("recruit".Length).Trim();

        if (sub.StartsWith("general ", System.StringComparison.OrdinalIgnoreCase))
        {
            var name = sub.Substring("general ".Length).Trim();
            return await _game.RecruitGeneralAsync(userId, name);
        }

        return "Usage: recruit general [name]  e.g. recruit general Aodh";
    }
}
