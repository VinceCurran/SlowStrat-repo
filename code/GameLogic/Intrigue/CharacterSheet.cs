using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace SlackStrategyGame.GameLogic;

// Who someone is: every general, fili, spy and messenger has one. The numbers (1 to 10) drive the
// rules; the background is for the player and the AI. Charisma and Intelligence were first saved
// under other names, which are kept in the log so older games still load.
public record CharacterSheet(
    [property: JsonPropertyName("Eloquence")] int Charisma, // charm and standing: how a fili gets people talking, and how a spy blends in
    int Guile,     // deceit: how a spy works, and how anyone avoids being caught
    [property: JsonPropertyName("Wits")] int Intelligence, // noticing what matters, and working out who is a spy
    int Loyalty,   // whether a captured spy gives up their ruler's name
    string Background,
    string? FosteredIn = null) // a province whose people treat them as one of their own
{
    private record Trait(string Text, int Charisma = 0, int Guile = 0, int Intelligence = 0, int Loyalty = 0);

    private static readonly Trait[] FiliOrigins =
    [
        new("Trained twelve years in a poets' school and knows the old tales by heart.", Charisma: 2),
        new("The child of a brehon, raised among arguments about law and honour-price.", Intelligence: 2),
        new("Left a monastery school after a quarrel with the abbot, and still reads Latin faster than most monks.", Intelligence: 1, Guile: 1),
        new("Once satirised a miserly king so sharply that he left his own feast.", Charisma: 2, Guile: 1, Loyalty: -1),
        new("Comes from a family of poets who have served this kingdom for five generations.", Charisma: 1, Loyalty: 2)
    ];

    private static readonly Trait[] SpyOrigins =
    [
        new("Drove cattle across every border in Ireland, not all of them honestly.", Guile: 2),
        new("Was a travelling comb-maker, welcome in every kitchen and noticed in none.", Guile: 1, Intelligence: 1),
        new("Spent a youth as a hostage in a rival's house and learned to listen without seeming to.", Intelligence: 2),
        new("Ran with a band of landless young warriors before the king granted a pardon.", Guile: 1, Loyalty: 1),
        new("Sang for supper with a company of jesters and can pass for almost anyone.", Charisma: 2, Guile: 1, Loyalty: -1)
    ];

    private static readonly Trait[] GeneralOrigins =
    [
        new("Has led cattle raids since the age of fourteen.", Guile: 1, Intelligence: 1),
        new("Grew up in the king's own household and learned war at the king's side.", Loyalty: 2),
        new("Fought for pay in three kingdoms before settling in this one.", Intelligence: 2, Loyalty: -1),
        new("Held a ford alone for a morning, and the poets still sing about it.", Charisma: 2),
        new("Is a younger child of a noble house, with everything to prove.", Charisma: 1, Intelligence: 1)
    ];

    private static readonly Trait[] MessengerOrigins =
    [
        new("Has ridden these roads since childhood.", Intelligence: 1),
        new("Took the work to get away from the farm.", Charisma: 1),
        new("Counts the seals twice at every stop.", Intelligence: 2),
        new("Would rather talk than ride.", Charisma: 1, Intelligence: -1)
    ];

    private static readonly Trait[] Quirks =
    [
        new("Drinks too freely and talks when drunk.", Charisma: 1, Guile: -2),
        new("Never forgets a face.", Intelligence: 2),
        new("Has expensive tastes, and debts.", Charisma: 1, Loyalty: -2),
        new("Owes the king a life.", Loyalty: 3),
        new("Is proud, and cannot let an insult pass.", Charisma: 1, Guile: -1),
        new("Trusts nobody, and sleeps lightly.", Guile: 1, Intelligence: 1, Charisma: -1),
        new("Makes friends everywhere, sometimes too easily.", Charisma: 2, Loyalty: -1)
    ];

    public static CharacterSheet Roll(EntityType type, IReadOnlyList<Province> provinces, Random dice)
    {
        var spy = type == EntityType.Spy;
        var origins = type switch
        {
            EntityType.Spy => SpyOrigins,
            EntityType.Envoy => FiliOrigins,
            EntityType.General => GeneralOrigins,
            _ => MessengerOrigins
        };
        var origin = origins[dice.Next(origins.Length)];
        var quirk = Quirks[dice.Next(Quirks.Length)];
        var foster = provinces.Count > 0 ? provinces[dice.Next(provinces.Count)].Name : null;

        int Stat(Func<Trait, int> pick, int bonus = 0) =>
            Math.Clamp(2 + dice.Next(4) + dice.Next(4) + bonus + pick(origin) + pick(quirk), 1, 10);

        return new CharacterSheet(
            Stat(t => t.Charisma, type == EntityType.Envoy ? 1 : 0), Stat(t => t.Guile, spy ? 1 : 0), Stat(t => t.Intelligence), Stat(t => t.Loyalty),
            string.Join(" ", new[] { origin.Text, foster == null ? null : $"Was fostered in {foster} and still has friends there.", quirk.Text }.Where(s => s != null)),
            foster);
    }

    // The same person every time for the same id, so nothing needs saving. For messengers, and for
    // generals who entered service before generals had sheets.
    public static CharacterSheet FromId(string id, EntityType type)
    {
        var seed = 17;
        foreach (var c in id) seed = unchecked(seed * 31 + c);
        return Roll(type, [], new Random(seed));
    }

    public string Describe() =>
        $"Charisma {Charisma}, Guile {Guile}, Intelligence {Intelligence}, Loyalty {Loyalty}\n_{Background}_";
}
