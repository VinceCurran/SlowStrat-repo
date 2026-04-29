using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SlackNet;
using SlackMessage = SlackNet.WebApi.Message;

namespace SlackStrategyGame.SlackBot;

public class CommandDispatcher
{
    private readonly IEnumerable<ICommand> _commands;
    private readonly ISlackApiClient _slack;

    public CommandDispatcher(IEnumerable<ICommand> commands, Commands.HelpCommand help)
    {
        var token = System.Environment.GetEnvironmentVariable("SLACK_BOT_TOKEN");
        _slack = new SlackServiceBuilder().UseApiToken(token).GetApiClient();
        help.SetCommands(commands);
        _commands = commands.Append(help);
    }

    public async Task HandleAsync(string userId, string text, string channel)
    {
        var normalized = text.TrimStart('/').Trim();
        var command = _commands.FirstOrDefault(c => c.Matches(normalized));

        string reply;
        if (command != null)
        {
            reply = await command.ExecuteAsync(userId, normalized);
        }
        else
        {
            var helpLines = _commands.Select(c => c.Help);
            reply = "Unknown command. Type *help* for a full list, or try:\n" +
                    string.Join("\n", helpLines.Select(h => "• " + h.Split('\n')[0]));
        }

        await _slack.Chat.PostMessage(new SlackMessage { Channel = channel, Text = reply });
    }
}
