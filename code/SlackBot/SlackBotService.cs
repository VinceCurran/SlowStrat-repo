using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using SlackNet;
using SlackNet.Events;
using Slack.NetStandard;

namespace SlackStrategyGame.SlackBot;

public class SlackBotService : BackgroundService
{
    private readonly ISlackApiClient _slack;
    private readonly SlackSocketModeClient _socket;
    private readonly SlackCommandHandler _handler;

    public SlackBotService(GameEngine engine, SlackCommandHandler handler)
    {
        var token = Environment.GetEnvironmentVariable("SLACK_BOT_TOKEN");
        _slack = new SlackServiceBuilder().UseApiToken(token).GetApiClient();
        _socket = new SlackServiceBuilder().UseApiToken(token).UseSocketMode().SocketModeClient;
        _handler = handler;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _socket.OnEvent<MessageEvent>(async e =>
        {
            if (e.Message.Text?.StartsWith("/order") == true)
            {
                await _handler.HandleCommand(e.Message.User, e.Message.Text, e.Channel);
            }
        });

        await _socket.Connect();
    }
}

