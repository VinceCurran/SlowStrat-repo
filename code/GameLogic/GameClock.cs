using System;

namespace SlackStrategyGame.GameLogic;

public class GameClock
{
    private readonly double _multiplier;
    private readonly TimeProvider _time;
    private DateTime? _eventTime;

    // multiplier: game-days per real day.
    // 1.0   = real time (1 game-day = 1 real day)
    // 1440  = 1 game-day = 1 real minute  (good for development)
    // 86400 = 1 game-day = 1 real second  (good for testing)
    public GameClock(double multiplier = 1.0, TimeProvider? time = null)
    {
        _multiplier = multiplier;
        _time = time ?? TimeProvider.System;
    }

    public DateTime RealNow => _time.GetUtcNow().UtcDateTime;

    // While an event is being processed this is the moment it was due, even if the bot was down or
    // the tick ran late. Marches stay on schedule and reports carry the right time.
    public DateTime Now => _eventTime ?? RealNow;

    public void EnterEvent(DateTime scheduledTime) => _eventTime = scheduledTime;
    public void LeaveEvent() => _eventTime = null;

    public DateTime After(double gameDays) => Now + ToRealTime(gameDays);

    public TimeSpan ToRealTime(double gameDays) =>
        TimeSpan.FromDays(gameDays / _multiplier);

    public double DaysBetween(DateTime from, DateTime to) =>
        Math.Max(0, (to - from).TotalDays * _multiplier);
}
