using System.Threading.Tasks;
using SlackStrategyGame.GameLogic;

namespace SlackStrategyGame.SlackBot.Commands;

public class DismissCommand : ICommand
{
    private readonly GameEngine _game;

    public DismissCommand(GameEngine game) => _game = game;

    public string Help => "dismiss [name]  — let a fili or spy go, once they are home, and stop paying them";

    public bool Matches(string text) =>
        text.StartsWith("dismiss ", System.StringComparison.OrdinalIgnoreCase);

    public Task<string> ExecuteAsync(string userId, string text) =>
        _game.DismissAgentAsync(userId, text["dismiss ".Length..].Trim());
}
