using System;
using System.Collections.Generic;
using System.Linq;

namespace SlackStrategyGame.GameLogic;

// Each kingdom's silver, in ungae (ounces). Rent comes in and wages go out continuously, so only the
// balance at the last change is kept and the rest is worked out when someone asks.
public class Treasuries
{
    public const double Opening = 40;
    public const double RentPerTrichaCet = 1; // per game-day

    private readonly GameState _state;
    private readonly Dictionary<string, (double Balance, DateTime AsOf)> _byFaction = new();

    public Treasuries(GameState state) => _state = state;

    public void Set(string factionId, double balance, DateTime asOf) => _byFaction[factionId] = (balance, asOf);

    public double Balance(string factionId)
    {
        if (!_byFaction.TryGetValue(factionId, out var t)) return 0;
        var days = _state.Clock.DaysBetween(t.AsOf, _state.Clock.Now);
        return Math.Max(0, t.Balance + days * (Income(factionId) - Wages(factionId)));
    }

    public double Income(string factionId) =>
        RentPerTrichaCet * _state.Map.AllRegions.Count(r => r.OwnedByFactionId == factionId);

    // Includes a spy who has been caught, until the news gets home and the ruler stops paying.
    public double Wages(string factionId) =>
        _state.Entities.AllOf<Agent>().Where(a => a.FactionId == factionId).Sum(a => a.State.PayPerDay);
}
