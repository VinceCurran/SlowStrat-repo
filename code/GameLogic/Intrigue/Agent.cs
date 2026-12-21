using System;
using System.Collections.Generic;

namespace SlackStrategyGame.GameLogic;

// How boldly an agent goes about their work. Bolder learns more, costs more and is caught more often.
public enum Stance
{
    Home,    // at their own ruler's seat: a spy there hunts for enemy spies, a fili waits
    Courtly, // a fili's ordinary business: praise, news and good manners
    Listen,  // keep eyes and ears open
    Probe,   // ask questions, buy drinks, loosen tongues
    Spy,     // read letters, bribe servants, copy what messengers carry
    Embedded // a spy living in a settlement with no ruler's court, watching who and what comes through
}

// Everything about an agent that changes. Logged whole each time, so the latest one wins on replay.
public record AgentState(
    Stance Stance = Stance.Home,
    string? PostedTo = null,              // the faction whose court they are sent to
    string Instructions = "",             // the ruler's own words, for the AI
    double PayPerDay = 0,                 // follows what the ruler last ordered, not where the agent is
    string? PostedPlace = null,           // or the settlement where they are embedded
    string? OrderedPlace = null,
    string? OrderedTo = null,             // where the ruler last sent them, which may no longer be true
    Stance OrderedStance = Stance.Home,
    bool Expelled = false,                // sent away, and not home yet to say so
    bool Caught = false,                  // dead, though their ruler may not have heard
    bool Unpaid = false,
    int Suspicion = 0,                    // how close an enemy spy hunter is to finding them
    IReadOnlyList<string>? BarredFrom = null, // courts that won't receive them again
    IReadOnlyList<string>? Told = null);      // what they have already reported

// Someone who gathers intelligence at a rival's seat. A Fili is a poet, received openly at any court
// and sent home if they overstep. A Spy lives unseen at a court or in a settlement, and dies if caught.
public class Agent : Entity
{
    public CharacterSheet Sheet { get; }
    public AgentState State { get; set; } = new();
    public AgentWorksEvent? NextWork { get; set; }

    public bool IsSpy => Type == EntityType.Spy;
    public override bool IsCovert => IsSpy;

    public Agent(string id, EntityType type, string factionId, Region location, CharacterSheet sheet)
        : base(id, type, factionId, location) => Sheet = sheet;

    public static string Title(EntityType type) => type == EntityType.Spy ? "Spy" : "Fili";

    public static double HireCost(EntityType type) => type == EntityType.Spy ? 20 : 15;

    // Silver per game-day.
    public static double Pay(EntityType type, Stance stance) => (type == EntityType.Spy, stance) switch
    {
        (true, Stance.Home) => 2,
        (true, Stance.Listen) => 3,
        (true, Stance.Probe or Stance.Embedded) => 4,
        (true, _) => 5,
        (false, Stance.Home) => 1,
        (false, Stance.Probe) => 3,
        (false, Stance.Spy) => 5,
        _ => 2
    };
}
