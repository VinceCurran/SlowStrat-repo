using System;
using System.Collections.Generic;
using System.Linq;

namespace SlackStrategyGame.GameLogic;

// One line of a character's record. About is who it concerns, if anyone.
public record Memory(DateTime When, string Text, string? About = null);

public enum TroubleKind { Raiders, Harvest, Feud, Threat, Hunted }

// Something a character needs help with. Asked lists everyone they have already written to about it.
public record Trouble(TroubleKind Kind, int Days = 0, string? By = null, IReadOnlyList<string>? Asked = null)
{
    public bool HasAsked(string id) => Asked?.Contains(id) == true;
    public Trouble WithAsked(string id) => this with { Asked = [.. Asked ?? [], id] };

    // A general who turns up can deal with these.
    public bool NeedsSpears => Kind is TroubleKind.Raiders or TroubleKind.Threat;
}

public enum PlotStage
{
    None,
    Sounding, // the leader is writing to others in secret
    Pledged,  // has promised to follow a leader
    Demanded, // the leader has openly told the king to rule or be replaced
    Risen     // marching on the king's seat, or camped outside it
}

// Everything about a character that changes from day to day. Logged whole each time, so the latest
// one wins on replay. Days are counted one at a time as they are lived, not from the clock, so nobody
// holds it against their king that the bot was switched off.
public record NpcState(
    double Favour = 60,           // towards their ruler, 0 to 100
    DateTime? LastThought = null,
    int DaysUnheard = 0,          // since the ruler last sent them anything
    int KingIdle = 0,             // since the ruler last did anything at all
    bool Reminded = false,        // has already written to ask why the king is silent
    Trouble? Trouble = null,
    int? PleaDays = null,         // since they asked the king for help, while they wait for an answer
    string? CalledTo = null,      // a lord who has asked this general for help
    bool OwnErrand = false,       // away from their place by their own choice, not by order
    string? Feared = null,        // the last rival they asked for help against
    IReadOnlyDictionary<string, int>? Ties = null, // friendship with other characters, -10 to 10
    string? Plot = null,          // the leader of the plot they belong to, which may be themselves
    PlotStage Stage = PlotStage.None,
    int StageDays = 0,
    IReadOnlyList<string>? Sounded = null, // a plot leader's: who they have written to,
    IReadOnlyList<string>? Pledged = null) // and who has promised to join
{
    public int Tie(string id) => Ties?.GetValueOrDefault(id) ?? 0;

    public NpcState WithTie(string id, int change)
    {
        var ties = Ties?.ToDictionary(t => t.Key, t => t.Value) ?? new Dictionary<string, int>();
        ties[id] = Math.Clamp(Tie(id) + change, -10, 10);
        return this with { Ties = ties };
    }

    public NpcState WithFavour(double change) => this with { Favour = Math.Clamp(Favour + change, 0, 100) };

    public NpcState WithoutPlot() => this with { Plot = null, Stage = PlotStage.None, StageDays = 0, Sounded = null, Pledged = null };
}

// Someone with a character sheet and a record of all that has happened to them.
public abstract class Npc : Entity
{
    public CharacterSheet Sheet { get; }
    public NpcState Mind { get; set; }
    public List<Memory> Record { get; } = new();
    public NpcThinksEvent? NextThought { get; set; }

    // False for a king with a player behind them. Everyone else thinks for themselves.
    public virtual bool HasOwnWill => true;

    protected Npc(string id, EntityType type, string factionId, Region location, CharacterSheet sheet)
        : base(id, type, factionId, location)
    {
        Sheet = sheet.Complete(id);
        Mind = new NpcState(Favour: 45 + Sheet.Loyalty * 3);
    }
}

// A noble who holds one of the kingdom's outer tricha cét for the king.
public class Lord : Npc
{
    public Region Holding { get; }

    public Lord(string id, string factionId, Region holding, CharacterSheet sheet)
        : base(id, EntityType.Lord, factionId, holding, sheet)
    {
        Holding = holding;
        Triggers.Add(new MoveOrderTrigger());
        Triggers.Add(new ReportOrderTrigger());
    }

    private static readonly string[] Names =
    [
        "Cathal", "Fergal", "Muirchertach", "Áed", "Flann", "Donnchad", "Diarmait", "Cellach", "Máel Dúin", "Conchobar",
        "Tigernach", "Fáelán", "Gormlaith", "Bran", "Lorcán", "Eithne", "Rónán", "Suibne", "Cináed", "Derbforgaill",
        "Domnall", "Finnguine", "Líadan", "Echu", "Ruaidrí", "Sadb", "Óengus", "Fiachna", "Mór", "Colmán"
    ];

    // A name nobody in the game goes by yet, whatever their title.
    public static string PickName(IEnumerable<string> taken, Random dice)
    {
        var used = taken.Select(id => id.Split(' ', 2)[^1]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var suffix = ""; ; suffix += " Óg")
        {
            var free = Names.Select(n => n + suffix).Where(n => !used.Contains(n)).ToList();
            if (free.Count > 0) return free[dice.Next(free.Count)];
        }
    }
}
