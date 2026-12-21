using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SlackStrategyGame.GameLogic;
using SlackStrategyGame.SlackBot;
using SlackStrategyGame.SlackBot.Commands;

var builder = Host.CreateDefaultBuilder(args)
    // No-op unless running under systemd; then enables Type=notify and journald-friendly logs.
    .UseSystemd()
    .ConfigureServices((context, services) =>
    {
        var multiplier = context.Configuration.GetValue<double>("TimeMultiplier", 1.0);
        var map = MapLoader.Load(context.Configuration.GetValue<string>("MapFile"));
        var clock = new GameClock(multiplier);
        var state = new GameState(map, clock);

        services.AddSingleton(state);
        services.AddSingleton(clock);
        services.AddSingleton<IGameNotifier, SlackNotifier>();
        // Optional: Claude plays the characters and understands plain English. Without a key the dice
        // decide alone, and players type commands.
        if (!string.IsNullOrWhiteSpace(System.Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY")))
        {
            services.AddSingleton<ClaudeJson>();
            services.AddSingleton<IAgentMind, ClaudeAgentMind>();
            services.AddSingleton<INpcMind, ClaudeNpcMind>();
            services.AddSingleton<IInterpreter, ClaudeInterpreter>();
        }
        services.AddSingleton<GameEngine>();

        // Commands — add new ICommand implementations here
        services.AddSingleton<ICommand, JoinCommand>();
        services.AddSingleton<ICommand, OrderCommand>();
        services.AddSingleton<ICommand, SendCommand>();
        services.AddSingleton<ICommand, GrantCommand>();
        services.AddSingleton<ICommand, JudgeCommand>();
        services.AddSingleton<ICommand, RecruitCommand>();
        services.AddSingleton<ICommand, DismissCommand>();
        services.AddSingleton<ICommand, ExpelCommand>();
        services.AddSingleton<ICommand, ShowCommand>();
        services.AddSingleton<HelpCommand>(); // not ICommand — wired via PlayerMessages

        services.AddSingleton<PlayerMessages>();
        services.AddSingleton<CommandDispatcher>();
        services.AddSingleton<SlackBotService>();
        services.AddHostedService(p => p.GetRequiredService<SlackBotService>());
        services.AddHostedService<GameLoopService>();

        var storeType = context.Configuration.GetValue<string>("EventStore", "InMemory");
        if (storeType == "Postgres")
        {
            var connectionString = context.Configuration.GetConnectionString("GameEvents");
            services.AddDbContextFactory<GameEventsDbContext>(opts => opts.UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure()));
            services.AddSingleton<IEventStore, PostgresEventStore>();
        }
        else
        {
            services.AddSingleton<IEventStore, InMemoryEventStore>();
        }
    });

await builder.Build().RunAsync();
