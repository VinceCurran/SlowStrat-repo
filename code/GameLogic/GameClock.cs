using System;

namespace SlackStrategyGame.GameLogic;

public class GameClock
{
    private readonly double _multiplier;

    // multiplier: game-days per real day.
    // 1.0   = real time (1 game-day = 1 real day)
    // 1440  = 1 game-day = 1 real minute  (good for development)
    // 86400 = 1 game-day = 1 real second  (good for testing)
    public GameClock(double multiplier = 1.0)
    {
        _multiplier = multiplier;
    }

    public DateTime Now => DateTime.UtcNow;

    public DateTime After(double gameDays) =>
        DateTime.UtcNow + TimeSpan.FromDays(gameDays / _multiplier);

    public TimeSpan ToRealTime(double gameDays) =>
        TimeSpan.FromDays(gameDays / _multiplier);
}
