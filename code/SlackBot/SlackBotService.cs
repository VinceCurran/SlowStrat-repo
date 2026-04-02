using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using SlackNet;
using SlackNet.Events;
using SlackNet.SocketMode;

namespace SlackStrategyGame.SlackBot;

public class SlackBotService : BackgroundService
{
    private readonly ISlackSocketModeClient _socket;
    private readonly SlackCommandHandler _handler;

    public SlackBotService(SlackCommandHandler handler)
    {
        var botToken = Environment.GetEnvironmentVariable("SLACK_BOT_TOKEN");
        var appToken = Environment.GetEnvironmentVariable("SLACK_APP_TOKEN");

        _handler = handler;
        _socket = new SlackServiceBuilder()
            .UseApiToken(botToken)
            .UseAppLevelToken(appToken)
            .RegisterEventHandler(new MessageEventHandler(_handler))
            .GetSocketModeClient();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _socket.Connect(new SocketModeConnectionOptions(), stoppingToken);
    }
}

file sealed class MessageEventHandler : IEventHandler<MessageEvent>
{
    private readonly SlackCommandHandler _handler;

    public MessageEventHandler(SlackCommandHandler handler) => _handler = handler;

    public async Task Handle(MessageEvent slackEvent)
    {
        if (slackEvent.Text?.StartsWith("/order") == true)
            await _handler.HandleCommand(slackEvent.User, slackEvent.Text, slackEvent.Channel);
    }
}
