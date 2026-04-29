using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SlackNet;
using SlackNet.Events;
using SlackNet.SocketMode;

namespace SlackStrategyGame.SlackBot;

public class SlackBotService : BackgroundService
{
    private readonly ISlackSocketModeClient _socket;
    private readonly CommandDispatcher _dispatcher;
    private readonly ILogger<SlackBotService> _logger;

    public SlackBotService(CommandDispatcher dispatcher, ILogger<SlackBotService> logger)
    {
        var botToken = Environment.GetEnvironmentVariable("SLACK_BOT_TOKEN");
        var appToken = Environment.GetEnvironmentVariable("SLACK_APP_TOKEN");

        _dispatcher = dispatcher;
        _logger = logger;
        _logger.LogInformation("SlackBotService: bot token present={BotToken}, app token present={AppToken}",
            !string.IsNullOrEmpty(botToken), !string.IsNullOrEmpty(appToken));

        _socket = new SlackServiceBuilder()
            .UseApiToken(botToken)
            .UseAppLevelToken(appToken)
            .RegisterEventHandler(new MessageEventHandler(_dispatcher, _logger))
            .GetSocketModeClient();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("SlackBotService: connecting to Slack via Socket Mode...");
        try
        {
            await _socket.Connect(new SocketModeConnectionOptions(), stoppingToken);
            _logger.LogInformation("SlackBotService: connected.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "SlackBotService: connection failed.");
            throw;
        }
    }
}

file sealed class MessageEventHandler : IEventHandler<MessageEvent>
{
    private readonly CommandDispatcher _dispatcher;
    private readonly Microsoft.Extensions.Logging.ILogger _logger;

    public MessageEventHandler(CommandDispatcher dispatcher, Microsoft.Extensions.Logging.ILogger logger)
    {
        _dispatcher = dispatcher;
        _logger = logger;
    }

    public async Task Handle(MessageEvent slackEvent)
    {
        if (slackEvent.BotId != null) return;
        var text = slackEvent.Text ?? "";
        if (string.IsNullOrWhiteSpace(text)) return;
        _logger.LogInformation("SlackBotService: received message from {User}: {Text}", slackEvent.User, text);
        await _dispatcher.HandleAsync(slackEvent.User, text, slackEvent.Channel);
    }
}
