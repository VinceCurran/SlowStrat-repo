using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;

namespace SlackStrategyGame.GameLogic;

public class GameLoopService : BackgroundService
{
    private readonly GameEngine _engine;

    public GameLoopService(GameEngine engine)
    {
        _engine = engine;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _engine.InitializeAsync();

        while (!stoppingToken.IsCancellationRequested)
        {
            await _engine.ProcessDueEventsAsync();
            await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
        }
    }
}
