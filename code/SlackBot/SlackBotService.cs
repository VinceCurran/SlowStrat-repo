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
        if (slackEvent.BotId != null || string.IsNullOrEmpty(slackEvent.User)) return;
        var text = slackEvent.Text ?? "";
        if (string.IsNullOrWhiteSpace(text)) return;

        // The game is played only in each player's private DM with the bot. Players reach each
        // other in-game by messenger, so the bot never acts on anything said in a shared channel.
        var isDirectMessage = slackEvent.ChannelType == "im" || slackEvent.Channel?.StartsWith('D') == true;
        if (!isDirectMessage)
        {
            if (_dispatcher.IsCommand(text))
                await _dispatcher.RedirectToDmAsync(slackEvent.User, slackEvent.Channel!);
            return;
        }

        // Don't log the text: orders and letters are private.
        _logger.LogInformation("SlackBotService: received DM from {User}", slackEvent.User);
        // Reading plain English can take several seconds. Slack sends a message again if it isn't
        // acknowledged within three, which would carry it out twice, so don't keep it waiting.
        _ = HandleDirectMessageAsync(slackEvent.User, text, slackEvent.Channel!);
    }

    private async Task HandleDirectMessageAsync(string user, string text, string channel)
    {
        try { await _dispatcher.HandleAsync(user, text, channel); }
        catch (Exception ex) { _logger.LogError(ex, "Could not handle a message from {User}", user); }
    }
}
