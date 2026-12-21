using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using SlackStrategyGame.GameLogic;
using SlackStrategyGame.SlackBot.Commands;
using Xunit;

namespace SlowStrat.Tests;

// Two kingdoms side by side, each with a seat (Lár) and four outer tricha cét one day from it.
public class CharacterTests
{
    private const string Aodh = "U1";

    private readonly TestClock _time = new();
    private readonly InMemoryEventStore _store = new();
    private readonly Inbox _inbox;
    private Random _dice = new(1);
    private INpcMind? _mind;
    private GameState _state = null!;
    private GameEngine _game = null!;

    public CharacterTests() => _inbox = new Inbox(_time);

    private async Task StartAsync()
    {
        string[] cells = ["Lár", "Thuaidh", "Theas", "Thiar", "Thoir"];
        var places = string.Join(",", new[] { "Mide", "Brega" }.Select((t, i) =>
            $$"""{"name":"P{{i}}","abbrev":"P{{i}}","row":0,"col":{{i}},"tuatha":[{"name":"{{t}}","trichaCeata":[{{string.Join(",", cells.Select(c => $$"""{"name":"{{t}} {{c}}"}"""))}}]}]}"""));
        var borders = string.Join(",", new[] { "Mide", "Brega" }.SelectMany(t => cells.Skip(1).Select(c => $$"""{"from":"{{t}} Lár","to":"{{t}} {{c}}"}"""))
            .Append("""{"from":"Mide Thoir","to":"Brega Thiar"}"""));
        _state = new GameState(MapLoader.LoadFromJson($$"""{"name":"Test","provinces":[{{places}}],"borders":[{{borders}}]}"""), new GameClock(1, _time));
        _game = new GameEngine(_state, _inbox, _store, dice: _dice, npcMind: _mind);
        await _game.InitializeAsync();
    }

    private async Task JoinAsync(int seed = 1, bool general = true)
    {
        _dice = new Random(seed);
        await StartAsync();
        await _game.JoinAsync(Aodh, "Aodh");
        if (general) await _game.RecruitGeneralAsync(Aodh, "Conall");
    }

    private async Task PassDaysAsync(double days, Func<Task>? eachDay = null)
    {
        for (var hour = 1; hour <= days * 24; hour++)
        {
            if (_mind != null) await Task.Delay(1); // let it answer
            _time.Now += TimeSpan.FromHours(1);
            await _game.ProcessDueEventsAsync();
            if (hour % 24 == 0 && eachDay != null) await eachDay();
        }
    }

    private King? King => _game.FindKingForUser(Aodh);
    private List<Lord> Lords => _state.Entities.AllOf<Lord>().ToList();
    private General Conall => _state.Entities.Get<General>("General Conall")!;
    private Task<string> ShowAsync(string what) => new ShowCommand(_state, _game).ExecuteAsync(Aodh, "show " + what);
    private double Day => (_time.Now - TestClock.Start).TotalDays;

    // Every character's state of mind and record, as saved.
    private string Minds() => JsonSerializer.Serialize(_state.Entities.AllOf<Npc>().OrderBy(n => n.Id)
        .Select(n => new { n.Id, n.Mind, n.Record, n.Sheet, At = n.Location.Name, Next = n.NextThought?.ScheduledTime }));

    private Task SetMindAsync(Npc npc, Func<NpcState, NpcState> change)
    {
        npc.Mind = change(npc.Mind);
        return _store.AppendFiredAsync(new PersistedEvent
            { OccurredAt = _time.Now, EventType = "NpcChanged", Payload = JsonSerializer.Serialize(new { npc.Id, State = npc.Mind }) });
    }

    [Fact]
    public async Task A_new_king_has_lords_on_the_outer_land()
    {
        await JoinAsync();
        Assert.Equal(3, Lords.Count);
        Assert.All(Lords, l => Assert.NotEqual(King!.Location, l.Location));
        Assert.All(Lords, l => Assert.Equal(King!.FactionId, l.FactionId));
        Assert.Contains(Lords[0].Id, await ShowAsync("court"));
        await StartAsync();
        Assert.Equal(3, Lords.Count);
    }

    [Fact]
    public async Task A_game_saved_before_lords_existed_gets_them_once()
    {
        await _store.AppendFiredAsync(new PersistedEvent { OccurredAt = _time.Now, EventType = "EntityRegistered",
            Payload = JsonSerializer.Serialize(new { Id = "King Aodh", EntityType = "King", FactionId = "Mide", LocationName = "Mide Lár", SlackUserId = Aodh }) });
        _time.Now += TimeSpan.FromDays(100); // long before the upgrade
        await StartAsync();
        var lords = Lords.Select(l => l.Id).ToList();
        Assert.Equal(3, lords.Count);
        await StartAsync();
        Assert.Equal(lords, Lords.Select(l => l.Id));
        await PassDaysAsync(3);
        Assert.All(Lords, l => Assert.True(l.Mind.KingIdle <= 3));
    }

    [Theory]
    [InlineData(1), InlineData(2), InlineData(3), InlineData(4), InlineData(5), InlineData(6)]
    public async Task A_king_who_does_nothing_is_warned_and_then_overthrown(int seed)
    {
        await JoinAsync(seed);
        while (Day < 60 && King != null) await PassDaysAsync(1);

        Assert.Null(King);
        Assert.InRange(Day, 18, 60);
        double First(string text) => _inbox.All.First(m => m.Text.Contains(text)).Day;
        var asked = _inbox.All.First(m => m.Text.StartsWith(":scroll:")).Day;
        var (demand, rising, fall) = (First("no king worth the name"), First("You had your chance"), First("You have been overthrown"));
        Assert.True(asked < demand && demand + 2 < rising && rising + 1 < fall, $"{asked} {demand} {rising} {fall}");

        // One of their own rules now, the vacant land has a new lord, and it all survives a restart.
        var usurper = _state.Entities.AllOf<King>().Single();
        Assert.True(usurper.HasOwnWill);
        Assert.Equal(3, Lords.Count(l => l.FactionId == usurper.FactionId));
        var before = Minds();
        await StartAsync();
        Assert.Equal(before, Minds());

        // Life goes on without a player, and the old one can start again.
        await PassDaysAsync(20);
        Assert.Equal(usurper.Id, _state.Entities.AllOf<King>().Single().Id);
        Assert.Contains("still belongs to a ruler who was overthrown", await _game.JoinAsync(Aodh, "Aodh"));
        Assert.Contains("You are now", await _game.JoinAsync(Aodh, "Colm"));
        Assert.Contains("weigh what you say", await LetterAndReplyAsync(usurper.Id));
    }

    private async Task<string> LetterAndReplyAsync(string to)
    {
        await _game.SendLetterAsync(Aodh, to, "Greetings.");
        await PassDaysAsync(10);
        return string.Join("\n", _inbox.For(Aodh));
    }

    [Theory]
    [InlineData(1), InlineData(2), InlineData(3), InlineData(4), InlineData(5), InlineData(6)]
    public async Task A_king_who_writes_now_and_then_keeps_the_throne(int seed)
    {
        await JoinAsync(seed);
        var day = 0;
        await PassDaysAsync(90, async () => { if (++day % 4 == 0) await _game.SendLetterAsync(Aodh, Lords[day / 4 % 3].Id, "What news from your land?"); });
        Assert.NotNull(King);
        Assert.DoesNotContain(_inbox.For(Aodh), m => m.Contains("no king worth the name"));
    }

    [Theory]
    [InlineData(1), InlineData(2), InlineData(3), InlineData(4)]
    public async Task Rebels_camped_outside_can_still_be_won_over(int seed)
    {
        await JoinAsync(seed);
        while (Day < 60 && !_inbox.For(Aodh).Any(m => m.Contains("You had your chance"))) await PassDaysAsync(1.0 / 24);
        foreach (var rebel in _state.Entities.AllOf<Npc>().Where(n => n.Mind.Stage == PlotStage.Risen).ToList())
        {
            await _game.GrantAsync(Aodh, rebel.Id, 9);
            await _game.SendLetterAsync(Aodh, rebel.Id, "You were right to be angry. I will do better.");
            await _game.GrantAsync(Aodh, rebel.Id, 5);
        }
        await PassDaysAsync(3);
        Assert.NotNull(King);
        Assert.Contains(_inbox.For(Aodh), m => m.Contains("laid down their arms") || m.Contains("and failed"));
        Assert.DoesNotContain(_state.Entities.AllOf<Npc>(), n => n.Mind.Stage == PlotStage.Risen);
        Assert.Equal(3, Lords.Count);
    }

    [Fact]
    public async Task Time_the_bot_was_off_is_not_held_against_the_king()
    {
        await JoinAsync();
        await PassDaysAsync(2);
        var before = Lords.ToDictionary(l => l.Id, l => l.Mind.KingIdle);
        _time.Now += TimeSpan.FromDays(60);
        await StartAsync();
        await PassDaysAsync(1.5);
        Assert.NotNull(King);
        Assert.All(Lords, l => Assert.InRange(l.Mind.KingIdle, 0, before[l.Id] + 2));
    }

    [Fact]
    public async Task Everything_survives_a_restart_at_any_moment()
    {
        await JoinAsync(3);
        while (King != null && Day < 60)
        {
            var before = Minds();
            await StartAsync();
            Assert.Equal(before, Minds());
            await PassDaysAsync(0.75);
        }
        Assert.Null(King);
    }

    [Fact]
    public async Task A_lord_in_trouble_asks_for_help_and_a_general_comes_unbidden()
    {
        await JoinAsync();
        var lord = Lords[0];
        await SetMindAsync(lord, m => m with { Trouble = new Trouble(TroubleKind.Raiders) });
        await PassDaysAsync(2.5);
        Assert.Contains(_inbox.For(Aodh), m => m.Contains(lord.Id) && m.Contains("Raiders are driving off cattle"));
        for (var i = 0; i < 9 && lord.Mind.Trouble != null; i++) await PassDaysAsync(1);

        Assert.Contains(Conall.Record, r => r.Text == $"I came to the aid of {lord.Id}.");
        Assert.True(lord.Mind.Tie(Conall.Id) >= 3);
        Assert.Contains(lord.Record, r => r.Text.Contains("though the king sent no one"));
    }

    [Theory]
    [InlineData(TroubleKind.Harvest, "silver")]
    [InlineData(TroubleKind.Feud, "letter")]
    [InlineData(TroubleKind.Raiders, "general")]
    public async Task The_king_can_answer_a_plea(TroubleKind kind, string how)
    {
        await JoinAsync();
        var lord = Lords[0];
        await SetMindAsync(lord, m => m with { Trouble = new Trouble(kind) });
        await PassDaysAsync(1.5);
        var favour = lord.Mind.Favour;
        if (how == "silver") Assert.Contains("sets out with 5 oz", await _game.GrantAsync(Aodh, lord.Id, 5));
        else if (how == "letter") await _game.SendLetterAsync(Aodh, lord.Id, "The field goes to the elder family.");
        else await _game.DispatchOrderAsync(Aodh, "Conall", $"move to {lord.Location.Name}");
        await PassDaysAsync(1.2);
        Assert.Null(lord.Mind.Trouble);
        Assert.True(lord.Mind.Favour > favour + 5);
        await PassDaysAsync(1.5);
        Assert.Contains(_inbox.For(Aodh), m => m.Contains($"arrives from *{lord.Id}*"));
    }

    [Fact]
    public async Task Judging_someone_needs_them_at_court_and_never_shows_the_true_sheet()
    {
        await JoinAsync();
        var lord = Lords[0];
        Assert.Contains("isn't at your court", await _game.JudgeAsync(Aodh, lord.Id));
        Assert.DoesNotContain("Loyalty", await ShowAsync(lord.Id));
        Assert.DoesNotContain(lord.Sheet.Personality, await ShowAsync(lord.Id));

        await _game.DispatchOrderAsync(Aodh, lord.Id, "come to court");
        await PassDaysAsync(2.1);
        Assert.Equal(King!.Location, lord.Location);
        var first = await _game.JudgeAsync(Aodh, lord.Id);
        Assert.Contains("Loyalty", first);
        Assert.Contains("Loyalty", await ShowAsync(lord.Id)); // remembered from now on
        Assert.Equal(first, await _game.JudgeAsync(Aodh, lord.Id));

        await _game.DispatchOrderAsync(Aodh, lord.Id, "go home");
        await PassDaysAsync(1.1);
        Assert.Equal(lord.Holding, lord.Location);
    }

    [Fact]
    public async Task One_character_can_be_asked_about_another()
    {
        await JoinAsync();
        Assert.Contains("know of nobody", await _game.DispatchOrderAsync(Aodh, "Conall", "report on Lord Nobody"));
        Assert.Contains("honest judge", await _game.DispatchOrderAsync(Aodh, "Conall", "report on General Conall"));
        await _game.DispatchOrderAsync(Aodh, "Conall", $"report on {Lords[0].Id}");
        await PassDaysAsync(0.1);
        Assert.Contains(_inbox.For(Aodh), m => m.Contains("General Conall") && m.Contains($"You ask what I make of {Lords[0].Id}") && m.Contains("I hardly know them"));
    }

    [Fact]
    public void Liars_hide_what_they_are_and_sharp_judges_see_through_it()
    {
        // How often a disloyal schemer is taken for a loyal servant.
        int Fooled(int guile, int eye) => Enumerable.Range(0, 200).Count(i =>
        {
            var land = new Region("X");
            var traitor = new Lord($"Lord {i}", "X", land, new CharacterSheet(5, guile, 5, 2, "", Ambition: 9, Initiative: 5, Personality: "A schemer."));
            var judge = new General($"General {i}", "X", land, new CharacterSheet(5, 5, eye, 5, "", Ambition: 5, Initiative: 5, Personality: "Plain."));
            var view = Appraisal.Describe(traitor, judge);
            return view.Contains("Loyalty high") || view.Contains("Loyalty very high") || view.Contains("Loyalty middling");
        });
        Assert.True(Fooled(10, 3) > 150, $"{Fooled(10, 3)}");
        Assert.True(Fooled(3, 9) < 10, $"{Fooled(3, 9)}");
    }

    [Fact]
    public async Task The_ai_chooses_and_writes_but_only_from_what_the_rules_allow()
    {
        var mind = new ScriptedMind();
        _mind = mind;
        await JoinAsync();
        await PassDaysAsync(4);
        Assert.Contains(Lords, l => l.Record.Any(r => r.Text.Contains("wrote to") && r.Text.Contains("From my own hand.")));
        Assert.All(mind.Briefs, b => Assert.DoesNotContain(b.Options, o => o.Id is "plot" or "rise"));

        await _game.SendLetterAsync(Aodh, Lords[0].Id, "How do you fare?");
        await PassDaysAsync(3);
        Assert.Contains(mind.Briefs, b => b.Answering == "How do you fare?" && b.Name == Lords[0].Id);
        Assert.Contains(_inbox.For(Aodh), m => m.Contains("From my own hand."));
        Assert.Contains("Personality: " + Lords[0].Sheet.Personality, ClaudeNpcMind.Describe(mind.Briefs.First(b => b.Name == Lords[0].Id)));
    }

    [Fact]
    public void The_ais_answer_is_kept_within_bounds() =>
        Assert.Equal(new NpcCounsel("nothing", "Come !channel now", 2),
            ClaudeNpcMind.Read("""{"choice":"nothing","letter":"*Come* <!channel>\nnow","feeling":9}"""));

    // Always writes to a friend if it can.
    private sealed class ScriptedMind : INpcMind
    {
        public readonly List<NpcBrief> Briefs = new();
        public Task<NpcCounsel?> DecideAsync(NpcBrief brief, DateTime neededBy)
        {
            lock (Briefs) Briefs.Add(brief);
            var choice = brief.Options.FirstOrDefault(o => o.Id.StartsWith("write:"))?.Id ?? "treason";
            return Task.FromResult<NpcCounsel?>(new NpcCounsel(choice, "From my own hand.", 0));
        }
    }

    private sealed class TestClock : TimeProvider
    {
        public static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public DateTime Now = Start;
        public override DateTimeOffset GetUtcNow() => new(Now);
    }

    private sealed class Inbox(TestClock time) : IGameNotifier
    {
        private readonly List<(string User, string Text, double Day)> _messages = new();
        public IEnumerable<(string Text, double Day)> All => _messages.Where(m => m.User == Aodh).Select(m => (m.Text, m.Day));
        public IEnumerable<string> For(string user) => _messages.Where(m => m.User == user).Select(m => m.Text);
        public Task NotifyAsync(string user, string message) { _messages.Add((user, message, (time.Now - TestClock.Start).TotalDays)); return Task.CompletedTask; }
    }
}
