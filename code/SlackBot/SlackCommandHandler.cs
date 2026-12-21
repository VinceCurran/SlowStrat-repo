using System.Threading.Tasks;
using SlackNet;
using SlackMessage = SlackNet.WebApi.Message;

namespace SlackStrategyGame.SlackBot;

public class CommandDispatcher
{
    private readonly PlayerMessages _messages;
    private readonly ISlackApiClient _slack;

    public CommandDispatcher(PlayerMessages messages)
    {
        var token = System.Environment.GetEnvironmentVariable("SLACK_BOT_TOKEN");
        _slack = new SlackServiceBuilder().UseApiToken(token).GetApiClient();
        _messages = messages;
    }

    public bool IsCommand(string text) => _messages.IsCommand(text);

    // Someone typed a command in a shared channel. Tell only them, and don't run it.
    public async Task RedirectToDmAsync(string userId, string channel)
    {
        await _slack.Chat.PostEphemeral(userId, new SlackMessage
        {
            Channel = channel,
            Text = "SlowStrat is played in private. Send your commands to me in a direct message, " +
                   "so your rivals can't see them. Nothing typed here was carried out."
        });
    }

    public async Task HandleAsync(string userId, string text, string channel)
    {
        var reply = await _messages.AnswerAsync(userId, text);
        await _slack.Chat.PostMessage(new SlackMessage { Channel = channel, Text = reply });
    }
}
