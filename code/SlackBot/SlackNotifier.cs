using System;
using System.Threading.Tasks;
using SlackNet;
using SlackNet.WebApi;
using SlackStrategyGame.GameLogic;

namespace SlackStrategyGame.SlackBot;

public class SlackNotifier : IGameNotifier
{
    private readonly ISlackApiClient _slack;

    public SlackNotifier()
    {
        var token = Environment.GetEnvironmentVariable("SLACK_BOT_TOKEN");
        _slack = new SlackServiceBuilder().UseApiToken(token).GetApiClient();
    }

    public async Task NotifyAsync(string slackUserId, string message)
    {
        // Slack accepts a user ID as the channel value for DMs
        await _slack.Chat.PostMessage(new Message
        {
            Channel = slackUserId,
            Text = message
        });
    }
}
