using System.Threading.Tasks;
using SlackStrategyGame.GameLogic;

namespace SlackStrategyGame.SlackBot.Commands;

public class ExpelCommand : ICommand
{
    private readonly GameEngine _game;

    public ExpelCommand(GameEngine game) => _game = game;

    public string Help => "expel [name]  — send a rival's fili away from your seat for good";

    public bool Matches(string text) =>
        text.StartsWith("expel ", System.StringComparison.OrdinalIgnoreCase);

    public Task<string> ExecuteAsync(string userId, string text) =>
        _game.ExpelAsync(userId, text["expel ".Length..].Trim());
}
