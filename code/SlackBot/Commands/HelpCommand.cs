using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SlackStrategyGame.SlackBot.Commands;

public class HelpCommand : ICommand
{
    private IEnumerable<ICommand> _others = [];

    public void SetCommands(IEnumerable<ICommand> others) => _others = others;

    public string Help => "help  — show this help";

    public bool Matches(string text) =>
        text.Equals("help", System.StringComparison.OrdinalIgnoreCase);

    public Task<string> ExecuteAsync(string userId, string text)
    {
        var lines = _others.Select(c => c.Help);
        return Task.FromResult("*Available commands:*\n" + string.Join("\n\n", lines) + "\n\nhelp  — show this help");
    }
}
