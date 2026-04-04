using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SlackStrategyGame.GameLogic;
using SlackStrategyGame.SlackBot;

var builder = Host.CreateDefaultBuilder(args)
    .ConfigureServices((context, services) =>
    {
        var multiplier = context.Configuration.GetValue<double>("TimeMultiplier", 1.0);
        var map = MapLoader.Load();
        var clock = new GameClock(multiplier);
        var state = new GameState(map, clock);

        services.AddSingleton(state);
        services.AddSingleton(clock);
        services.AddSingleton<IGameNotifier, SlackNotifier>();
        services.AddSingleton<GameEngine>();
        services.AddSingleton<SlackCommandHandler>();
        services.AddSingleton<SlackBotService>();
        services.AddHostedService(p => p.GetRequiredService<SlackBotService>());
        services.AddHostedService<GameLoopService>();

        var storeType = context.Configuration.GetValue<string>("EventStore", "InMemory");
        if (storeType == "Postgres")
        {
            var connectionString = context.Configuration.GetConnectionString("GameEvents");
            services.AddDbContextFactory<GameEventsDbContext>(opts => opts.UseNpgsql(connectionString));
            services.AddSingleton<IEventStore, PostgresEventStore>();
        }
        else
        {
            services.AddSingleton<IEventStore, InMemoryEventStore>();
        }
    });

await builder.Build().RunAsync();
