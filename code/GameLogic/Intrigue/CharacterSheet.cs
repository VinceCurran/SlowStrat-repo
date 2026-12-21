using System;
using System.Collections.Generic;
using System.Linq;

namespace SlackStrategyGame.GameLogic;

// Who an agent is. The numbers (1 to 10) drive the rules; the background is for the player and the AI.
public record CharacterSheet(
    int Eloquence, // charm and standing: how a fili gets people talking
    int Guile,     // deceit: how a spy works, and how anyone avoids being caught
    int Wits,      // noticing what matters, and noticing spies
    int Loyalty,   // whether a captured spy gives up their ruler's name
    string Background,
    string? FosteredIn = null) // a province whose people treat them as one of their own
{
    private record Trait(string Text, int Eloquence = 0, int Guile = 0, int Wits = 0, int Loyalty = 0);

    private static readonly Trait[] FiliOrigins =
    [
        new("Trained twelve years in a poets' school and knows the old tales by heart.", Eloquence: 2),
        new("The child of a brehon, raised among arguments about law and honour-price.", Wits: 2),
        new("Left a monastery school after a quarrel with the abbot, and still reads Latin faster than most monks.", Wits: 1, Guile: 1),
        new("Once satirised a miserly king so sharply that he left his own feast.", Eloquence: 2, Guile: 1, Loyalty: -1),
        new("Comes from a family of poets who have served this kingdom for five generations.", Eloquence: 1, Loyalty: 2)
    ];

    private static readonly Trait[] SpyOrigins =
    [
        new("Drove cattle across every border in Ireland, not all of them honestly.", Guile: 2),
        new("Was a travelling comb-maker, welcome in every kitchen and noticed in none.", Guile: 1, Wits: 1),
        new("Spent a youth as a hostage in a rival's house and learned to listen without seeming to.", Wits: 2),
        new("Ran with a band of landless young warriors before the king granted a pardon.", Guile: 1, Loyalty: 1),
        new("Sang for supper with a company of jesters and can pass for almost anyone.", Eloquence: 2, Guile: 1, Loyalty: -1)
    ];

    private static readonly Trait[] Quirks =
    [
        new("Drinks too freely and talks when drunk.", Eloquence: 1, Guile: -2),
        new("Never forgets a face.", Wits: 2),
        new("Has expensive tastes, and debts.", Eloquence: 1, Loyalty: -2),
        new("Owes the king a life.", Loyalty: 3),
        new("Is proud, and cannot let an insult pass.", Eloquence: 1, Guile: -1),
        new("Trusts nobody, and sleeps lightly.", Guile: 1, Wits: 1, Eloquence: -1),
        new("Makes friends everywhere, sometimes too easily.", Eloquence: 2, Loyalty: -1)
    ];

    public static CharacterSheet Roll(EntityType type, IReadOnlyList<Province> provinces, Random dice)
    {
        var spy = type == EntityType.Spy;
        var origins = spy ? SpyOrigins : FiliOrigins;
        var origin = origins[dice.Next(origins.Length)];
        var quirk = Quirks[dice.Next(Quirks.Length)];
        var foster = provinces.Count > 0 ? provinces[dice.Next(provinces.Count)].Name : null;

        int Stat(Func<Trait, int> pick, int bonus = 0) =>
            Math.Clamp(2 + dice.Next(4) + dice.Next(4) + bonus + pick(origin) + pick(quirk), 1, 10);

        return new CharacterSheet(
            Stat(t => t.Eloquence, spy ? 0 : 1), Stat(t => t.Guile, spy ? 1 : 0), Stat(t => t.Wits), Stat(t => t.Loyalty),
            string.Join(" ", new[] { origin.Text, foster == null ? null : $"Was fostered in {foster} and still has friends there.", quirk.Text }.Where(s => s != null)),
            foster);
    }

    public string Describe() =>
        $"Eloquence {Eloquence}, Guile {Guile}, Wits {Wits}, Loyalty {Loyalty}\n_{Background}_";
}
