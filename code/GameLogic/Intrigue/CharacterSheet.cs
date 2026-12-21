using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace SlackStrategyGame.GameLogic;

// Who someone is: every general, lord, fili, spy and messenger has one. See docs/character-sheet.md. The numbers (1 to 10) drive the
// rules; the background is for the player and the AI. Charisma and Intelligence were first saved
// under other names, which are kept in the log so older games still load.
public record CharacterSheet(
    [property: JsonPropertyName("Eloquence")] int Charisma, // charm and standing: how a fili gets people talking, and how a spy blends in
    int Guile,     // deceit: how a spy works, and how anyone avoids being caught
    [property: JsonPropertyName("Wits")] int Intelligence, // noticing what matters, and working out who is a spy
    int Loyalty,   // whether a captured spy gives up their ruler's name
    string Background,
    string? FosteredIn = null, // a province whose people treat them as one of their own
    int Ambition = 0,   // how fast neglect turns to resentment, and how readily they join a plot
    int Initiative = 0, // how soon they act without being told
    string Personality = "")
{
    private record Trait(string Text, int Charisma = 0, int Guile = 0, int Intelligence = 0, int Loyalty = 0, int Ambition = 0, int Initiative = 0);

    private static readonly Trait[] Temperaments =
    [
        new("Patient and dutiful. Waits to be told, then does exactly what was asked.", Loyalty: 1, Ambition: -2, Initiative: -2),
        new("Restless. Can't sit still while there is something to be done.", Initiative: 3),
        new("Proud. Counts every slight, and expects to be asked before things are decided.", Ambition: 2),
        new("Cautious. Sees trouble coming, and asks for help before it arrives.", Intelligence: 1, Initiative: -1),
        new("Warm-hearted. Writes to friends often, and forgives easily.", Charisma: 1, Loyalty: 1, Ambition: -1),
        new("A schemer. Smiles, agrees, and keeps count of who owes what.", Guile: 1, Ambition: 3),
        new("Blunt. Says what others only think, to anyone, including the king.", Guile: -1, Initiative: 2),
        new("Easy-going. Would rather feast than quarrel, and lets most things pass.", Charisma: 1, Ambition: -2, Initiative: -1)
    ];

    private static readonly Trait[] LordOrigins =
    [
        new("Holds land the family has farmed since before the saints came.", Loyalty: 1, Ambition: 1),
        new("Won back the family's land in a lawsuit that lasted eleven years.", Intelligence: 2),
        new("Is descended from kings, and mentions it at every feast.", Charisma: 1, Ambition: 2),
        new("Was given land for standing by the king in a bad year.", Loyalty: 3),
        new("Has married well three times, and is owed favours by half the province.", Charisma: 1, Guile: 1)
    ];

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
            EntityType.Lord or EntityType.King => LordOrigins,
            _ => MessengerOrigins
        };
        var origin = origins[dice.Next(origins.Length)];
        var quirk = Quirks[dice.Next(Quirks.Length)];
        var foster = provinces.Count > 0 ? provinces[dice.Next(provinces.Count)].Name : null;

        var temperament = Temperaments[dice.Next(Temperaments.Length)];

        int Stat(Func<Trait, int> pick, int bonus = 0) =>
            Math.Clamp(2 + dice.Next(4) + dice.Next(4) + bonus + pick(origin) + pick(quirk) + pick(temperament), 1, 10);

        return new CharacterSheet(
            Stat(t => t.Charisma, type == EntityType.Envoy ? 1 : 0), Stat(t => t.Guile, spy ? 1 : 0), Stat(t => t.Intelligence), Stat(t => t.Loyalty),
            string.Join(" ", new[] { origin.Text, foster == null ? null : $"Was fostered in {foster} and still has friends there.", quirk.Text }.Where(s => s != null)),
            foster, Stat(t => t.Ambition), Stat(t => t.Initiative), temperament.Text);
    }

    // Fills in what sheets saved before characters had wills of their own leave out.
    public CharacterSheet Complete(string id)
    {
        if (Personality != "" && Ambition > 0 && Initiative > 0) return this;
        var dice = new Random(Seed(id));
        var temperament = Temperaments[dice.Next(Temperaments.Length)];
        int Stat(int trait) => Math.Clamp(2 + dice.Next(4) + dice.Next(4) + trait, 1, 10);
        return this with { Ambition = Stat(temperament.Ambition), Initiative = Stat(temperament.Initiative), Personality = temperament.Text };
    }

    // A temperament other than their own, for someone who hides it well.
    public static string Disguise(CharacterSheet sheet, Random dice)
    {
        var others = Temperaments.Where(t => t.Text != sheet.Personality && t.Ambition <= 0).ToList();
        return others[dice.Next(others.Count)].Text;
    }

    // The same person every time for the same id, so nothing needs saving. For messengers, and for
    // generals who entered service before generals had sheets.
    public static CharacterSheet FromId(string id, EntityType type) => Roll(type, [], new Random(Seed(id)));

    private static int Seed(string id)
    {
        var seed = 17;
        foreach (var c in id) seed = unchecked(seed * 31 + c);
        return seed;
    }

    // The truth, which is for the rules and the AI. Players see an Appraisal.
    public string Describe() =>
        $"Charisma {Charisma}, Guile {Guile}, Intelligence {Intelligence}, Loyalty {Loyalty}, Ambition {Ambition}, Initiative {Initiative}\n_{Background} {Personality}_";
}
