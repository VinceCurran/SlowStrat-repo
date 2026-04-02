using System;
using System.Threading.Tasks;
using SlackNet;
using SlackStrategyGame.GameLogic;
using SlackMessage = SlackNet.WebApi.Message;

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
        await _slack.Chat.PostMessage(new SlackMessage
        {
            Channel = slackUserId,
            Text = message
        });
    }
}
