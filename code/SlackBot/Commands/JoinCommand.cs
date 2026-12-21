using System.Threading.Tasks;
using SlackStrategyGame.GameLogic;

namespace SlackStrategyGame.SlackBot.Commands;

public class JoinCommand : ICommand
{
    private readonly GameEngine _game;

    public JoinCommand(GameEngine game) => _game = game;

    public string Help => "join [name]  — claim a kingdom and become its ruler\n  e.g. join Aodh";

    public bool Matches(string text) =>
        text.Equals("join", System.StringComparison.OrdinalIgnoreCase) ||
        text.StartsWith("join ", System.StringComparison.OrdinalIgnoreCase);

    public Task<string> ExecuteAsync(string userId, string text) =>
        _game.JoinAsync(userId, text.Length > 4 ? text[4..] : "");
}
