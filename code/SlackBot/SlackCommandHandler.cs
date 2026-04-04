using System;
using System.Threading.Tasks;
using SlackNet;
using SlackStrategyGame.GameLogic;
using SlackMessage = SlackNet.WebApi.Message;

namespace SlackStrategyGame.SlackBot;

public class SlackCommandHandler
{
    private readonly GameEngine _game;
    private readonly ISlackApiClient _slack;

    public SlackCommandHandler(GameEngine game)
    {
        var token = Environment.GetEnvironmentVariable("SLACK_BOT_TOKEN");
        _slack = new SlackServiceBuilder().UseApiToken(token).GetApiClient();
        _game = game;
    }

    public async Task HandleCommand(string userId, string text, string channel)
    {
        // Format: /order [recipientId] [message content]
        var parts = text.Split(" ", 3);
        if (parts.Length < 3)
        {
            await _slack.Chat.PostMessage(new SlackMessage
            {
                Channel = channel,
                Text = "Usage: /order [recipientId] [message]  e.g. /order GeneralL move to Prague"
            });
            return;
        }

        string recipientId = parts[1];
        string content = parts[2];

        string response = await _game.DispatchOrderAsync(userId, recipientId, content);
        await _slack.Chat.PostMessage(new SlackMessage { Channel = channel, Text = response });
    }
}
