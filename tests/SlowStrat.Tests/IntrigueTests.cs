using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using SlackStrategyGame.GameLogic;
using SlackStrategyGame.SlackBot.Commands;
using Xunit;

namespace SlowStrat.Tests;

// The same straight road as FogOfWarTests: T0 X to T4 X, one day apart. Aodh sits at T0, Niall at T2, Brian at T4.
public class IntrigueTests
{
    private const string Aodh = "U1", Niall = "U2", Brian = "U3";
    private static readonly CharacterSheet Able = new(8, 6, 8, 6, "Able.");

    private readonly TestClock _time = new();
    private readonly InMemoryEventStore _store = new();
    private readonly Inbox _inbox = new();
    private readonly LoadedDice _dice = new();
    private IAgentMind? _mind;
    private GameState _state = null!;
    private GameEngine _game = null!;

    private async Task StartAsync()
    {
        var places = string.Join(",", Enumerable.Range(0, 5).Select(i =>
            $$"""{"name":"P{{i}}","abbrev":"P{{i}}","row":0,"col":{{i}},"tuatha":[{"name":"T{{i}}","trichaCeata":[{"name":"T{{i}} X"}{{(i == 3 ? ",{\"name\":\"T3 Wilds\"}" : "")}}]}]}"""));
        var borders = string.Join(",", Enumerable.Range(0, 4).Select(i => $$"""{"from":"T{{i}} X","to":"T{{i + 1}} X"}""")
            .Append("""{"from":"T3 X","to":"T3 Wilds"}"""));
        _state = new GameState(MapLoader.LoadFromJson($$"""{"name":"Road","provinces":[{{places}}],"borders":[{{borders}}]}"""), new GameClock(1, _time));
        _game = new GameEngine(_state, _inbox, _store, _mind, _dice);
        await _game.InitializeAsync();
    }

    private async Task PlayersAsync(params (string Id, string Type, int Home, CharacterSheet Sheet)[] agents)
    {
        await RegisterAsync("King Aodh", "King", 0, Aodh);
        await RegisterAsync("King Niall", "King", 2, Niall);
        await RegisterAsync("King Brian", "King", 4, Brian);
        await RegisterAsync("General Conall", "General", 2);
        foreach (var a in agents) await RegisterAsync(a.Id, a.Type, a.Home, sheet: a.Sheet);
        foreach (var faction in new[] { "T0", "T2", "T4" }) await SilverAsync(faction, 500);
        await StartAsync();
    }

    private Task LogAsync(string type, object payload) => _store.AppendFiredAsync(new PersistedEvent
        { OccurredAt = _time.Now, EventType = type, Payload = JsonSerializer.Serialize(payload) });

    private Task RegisterAsync(string id, string type, int home, string? user = null, CharacterSheet? sheet = null) =>
        LogAsync("EntityRegistered", new { Id = id, EntityType = type, FactionId = $"T{home}", LocationName = $"T{home} X", SlackUserId = user, Sheet = sheet });

    private Task SilverAsync(string faction, double balance) =>
        LogAsync("SilverSettled", new { FactionId = faction, Balance = balance, AsOf = _time.Now });

    private async Task PassDaysAsync(double days)
    {
        for (var hours = days * 24; hours > 0; hours--)
        {
            _time.Now += TimeSpan.FromHours(Math.Min(1, hours));
            await _game.ProcessDueEventsAsync();
        }
    }

    private Task<string> ShowAsync(string user, string what) => new ShowCommand(_state, _game).ExecuteAsync(user, "show " + what);
    private Agent? Get(string id) => _state.Entities.Get<Agent>(id);

    [Fact]
    public async Task Hiring_costs_silver_and_wages_drain_it()
    {
        await RegisterAsync("King Aodh", "King", 0, Aodh);
        await StartAsync();
        Assert.Contains("Charisma", await _game.RecruitAgentAsync(Aodh, EntityType.Envoy, "Dallán"));
        Assert.Contains("Silver: 25 oz. Income 1, wages 1", await ShowAsync(Aodh, "silver"));
        Assert.Contains("enters your service", await _game.RecruitAgentAsync(Aodh, EntityType.Spy, "Dub"));
        Assert.Contains("costs 20 oz", await _game.RecruitAgentAsync(Aodh, EntityType.Spy, "Fear"));
        await PassDaysAsync(1);
        Assert.Equal(3, _state.Silver.Balance("T0"), 3); // 40 - 15 - 20, then +1 rent -1 -2 wages
        await StartAsync();
        Assert.Equal(3, _state.Silver.Balance("T0"), 3);
        await PassDaysAsync(5);
        Assert.Equal(0, _state.Silver.Balance("T0"), 3);
        Assert.Contains("leaves your service", await _game.DismissAgentAsync(Aodh, "Dub"));
        Assert.DoesNotContain("Dub", await ShowAsync(Aodh, "agents"));
        await StartAsync();
        Assert.Null(Get("Spy Dub"));
    }

    [Fact]
    public async Task Listening_fili_sends_home_what_the_court_knows_by_messenger()
    {
        await PlayersAsync(("Fili Dallán", "Envoy", 0, Able));
        var reply = await _game.DispatchOrderAsync(Aodh, "Dallán", "go to King Niall and listen");
        Assert.Contains("go to King Niall's seat at T2 X and listen", reply);
        await PassDaysAsync(3.5); // two on the road, one at court; the report needs two more
        Assert.Contains(_inbox.For(Niall), m => m.StartsWith(":eyes:") && m.Contains("Fili Dallán of T0 has arrived"));
        Assert.DoesNotContain("Conall (seen just now", await ShowAsync(Aodh, "enemies"));
        await PassDaysAsync(2);
        Assert.Contains(_inbox.For(Aodh), m => m.Contains("From King Niall's seat"));
        Assert.Contains("General Conall", await ShowAsync(Aodh, "enemies"));
        Assert.DoesNotContain(_inbox.For(Aodh), m => m.Contains("I read a letter") || m.Contains("treasury holds"));
    }

    [Fact]
    public async Task Boldest_agents_read_letters_and_find_out_about_spies()
    {
        await PlayersAsync(("Spy Dub", "Spy", 0, Able), ("Spy Lom", "Spy", 2, Able));
        await _game.DispatchOrderAsync(Niall, "Lom", "go to King Brian and spy");
        await _game.DispatchOrderAsync(Aodh, "Dub", "go to King Niall");
        await PassDaysAsync(1.5);
        await _game.SendLetterAsync(Niall, "King Brian", "Let us divide his land");
        await _game.SendLetterAsync(Niall, "King Aodh", "We are friends");
        await PassDaysAsync(6);
        Assert.Contains(_inbox.For(Aodh), m => m.Contains("from King Niall to King Brian: \"Let us divide his land\""));
        Assert.DoesNotContain(_inbox.For(Aodh), m => m.Contains("I read a letter") && m.Contains("We are friends"));
        Assert.Contains("Spy Lom", await ShowAsync(Aodh, "enemies"));
        // Nobody noticed either spy.
        Assert.DoesNotContain(_inbox.For(Niall), m => m.Contains("Dub"));
        Assert.DoesNotContain("Dub", await ShowAsync(Niall, "enemies"));
        // Each thing is only told once.
        Assert.Single(_inbox.For(Aodh), m => m.Contains("divide his land"));
    }

    [Fact]
    public async Task Caught_spy_dies_and_their_ruler_learns_only_when_word_gets_home()
    {
        await PlayersAsync(("Spy Dub", "Spy", 0, Able), ("Spy Lom", "Spy", 2, Able));
        await _game.DispatchOrderAsync(Aodh, "Dub", "spy on King Niall");
        await PassDaysAsync(2.5);
        _dice.Luck = 0;
        await PassDaysAsync(1);
        Assert.Contains(_inbox.For(Niall), m => m.Contains("Spy Lom caught a spy") && m.Contains("Dub"));
        Assert.DoesNotContain(_inbox.For(Aodh), m => m.Contains("caught"));
        Assert.Contains("Spy Dub", await ShowAsync(Aodh, "agents"));
        Assert.Contains("wages 5", await ShowAsync(Aodh, "silver"));
        await _game.DispatchOrderAsync(Aodh, "Dub", "come home"); // too late
        await StartAsync();
        await PassDaysAsync(2);
        Assert.Contains(_inbox.For(Aodh), m => m.StartsWith(":skull:") && m.Contains("Spy Dub"));
        Assert.Contains("wages 0", await ShowAsync(Aodh, "silver"));
        await PassDaysAsync(3);
        Assert.DoesNotContain("Dub", await ShowAsync(Aodh, "agents"));
        await StartAsync();
        Assert.Null(Get("Spy Dub"));
        Assert.DoesNotContain(await _store.LoadPendingEventsAsync(), e => e.EventType != nameof(NpcThinksEvent));
    }

    [Fact]
    public async Task Guards_catch_spies_that_would_otherwise_slip_by()
    {
        _dice.Luck = 0.10; // caught if the risk is over 10%
        await PlayersAsync(("Spy Dub", "Spy", 0, Able));
        await _game.DispatchOrderAsync(Aodh, "Dub", "go to King Niall and spy");
        await PassDaysAsync(4);
        Assert.False(Get("Spy Dub")!.State.Caught);
        await _game.RecruitAgentAsync(Niall, EntityType.Spy, "Lom");
        await PassDaysAsync(1);
        Assert.True(Get("Spy Dub")!.State.Caught);
    }

    [Fact]
    public async Task Caught_fili_goes_home_and_is_not_received_again()
    {
        await PlayersAsync(("Fili Dallán", "Envoy", 0, Able));
        await _game.DispatchOrderAsync(Aodh, "Fili Dallán", "go to King Niall and spy");
        await PassDaysAsync(2.5);
        _dice.Luck = 0;
        await PassDaysAsync(0.6);
        Assert.Contains(_inbox.For(Niall), m => m.Contains("prying into your affairs"));
        // The refusal must not give away that they were sent home.
        Assert.Contains("Order dispatched", await _game.DispatchOrderAsync(Aodh, "Fili Dallán", "listen"));
        await StartAsync();
        await PassDaysAsync(5);
        Assert.Equal("T0 X", Get("Fili Dallán")!.Location.Name);
        Assert.Contains(_inbox.For(Aodh), m => m.Contains("sent away in disgrace") && m.Contains("King Niall"));
        Assert.Contains("never to receive", await _game.DispatchOrderAsync(Aodh, "Fili Dallán", "go to King Niall and be courtly"));
        Assert.Contains("Order dispatched", await _game.DispatchOrderAsync(Aodh, "Fili Dallán", "go to King Brian and be courtly"));
        Assert.Contains("wages 2", await ShowAsync(Aodh, "silver"));
    }

    [Fact]
    public async Task A_ruler_can_expel_a_visiting_fili_but_not_name_a_spy()
    {
        await PlayersAsync(("Fili Dallán", "Envoy", 0, Able), ("Spy Dub", "Spy", 0, Able));
        await _game.DispatchOrderAsync(Aodh, "Dallán", "visit King Niall");
        await _game.DispatchOrderAsync(Aodh, "Dub", "visit King Niall");
        await PassDaysAsync(2.1);
        Assert.Contains("No visiting fili", await _game.ExpelAsync(Niall, "Dub"));
        Assert.Contains("sent from your hall", await _game.ExpelAsync(Niall, "Dallán"));
        await PassDaysAsync(3);
        Assert.Equal("T0 X", Get("Fili Dallán")!.Location.Name);
    }

    [Fact]
    public async Task Embedded_spy_copies_letters_and_the_original_still_arrives()
    {
        await PlayersAsync(("Spy Dub", "Spy", 0, Able));
        Assert.Contains("live unseen in T3 X", await _game.DispatchOrderAsync(Aodh, "Dub", "embed in T3"));
        await PassDaysAsync(3.5);
        Assert.Contains("live unseen in T3 X", await ShowAsync(Aodh, "agents"));
        _dice.Luck = 0.3; // good enough to get at the satchel unnoticed
        await _game.SendLetterAsync(Niall, "King Brian", "Strike at midsummer");
        await PassDaysAsync(0.5);
        await StartAsync(); // the letter is on the road
        await PassDaysAsync(2);
        Assert.Contains(_inbox.For(Brian), m => m.Contains("Strike at midsummer") && !m.Contains(":warning:"));
        Assert.DoesNotContain(_inbox.For(Aodh), m => m.Contains("midsummer"));
        await PassDaysAsync(2);
        Assert.Single(_inbox.For(Aodh), m => m.Contains("a messenger from King Niall to King Brian") && m.Contains("Strike at midsummer"));
    }

    [Fact]
    public async Task A_messenger_who_notices_warns_the_ruler_they_ride_to()
    {
        await PlayersAsync(("Spy Dub", "Spy", 0, Able));
        await _game.DispatchOrderAsync(Aodh, "Dub", "embed in T3");
        await PassDaysAsync(3.5);
        await _game.SendLetterAsync(Niall, "King Brian", "Strike at midsummer");
        await PassDaysAsync(0.9);
        _dice.Luck = 0.1;
        await PassDaysAsync(0.2);
        _dice.Luck = 0.99;
        await StartAsync();
        await PassDaysAsync(1);
        Assert.Contains(_inbox.For(Brian), m => m.Contains("Strike at midsummer") && m.Contains("satchel at T3 X"));
    }

    [Fact]
    public async Task An_intercepted_message_can_be_intercepted_in_turn_but_not_for_ever()
    {
        await PlayersAsync(("Spy Dub", "Spy", 0, Able), ("Spy Lom", "Spy", 2, Able));
        await _game.DispatchOrderAsync(Aodh, "Dub", "embed in T3");
        await PassDaysAsync(3.5);
        _dice.Luck = 0.3;
        await _game.SendLetterAsync(Niall, "King Brian", "Strike at midsummer");
        await PassDaysAsync(1.5); // copied at T3 after one day; the copy rides home past T2
        Assert.DoesNotContain(_inbox.For(Niall), m => m.Contains("midsummer"));
        await PassDaysAsync(1);
        // Niall's guard finds out both that the letter leaked and who has a spy.
        Assert.Single(_inbox.For(Niall), m => m.Contains("a messenger from Spy Dub to King Aodh") && m.Contains("Strike at midsummer"));
        _dice.Luck = 0.99;
        await PassDaysAsync(10);
        Assert.Single(_inbox.For(Aodh), m => m.Contains("midsummer"));
        Assert.DoesNotContain(await _store.LoadPendingEventsAsync(), p => p.EventType is nameof(MessengerPassesEvent) or nameof(MessengerArrivesEvent));
    }

    [Fact]
    public async Task Intercepted_reports_give_up_the_sightings_they_carry_even_after_a_restart()
    {
        await PlayersAsync(("Spy Dub", "Spy", 0, Able));
        await _game.DispatchOrderAsync(Niall, "Conall", "move to T4 X");
        await _game.DispatchOrderAsync(Aodh, "Dub", "embed in T3");
        await PassDaysAsync(3.5);
        await _game.DispatchOrderAsync(Niall, "Conall", "report"); // rides to T4
        await PassDaysAsync(2.2);
        await StartAsync(); // Conall's answer is on the road from T4
        _dice.Luck = 0.3;
        await PassDaysAsync(5);
        Assert.Contains(_inbox.For(Aodh), m => m.Contains("a messenger from General Conall to King Niall"));
        Assert.Contains("General Conall", await ShowAsync(Aodh, "enemies"));
        Assert.Contains("at T4 X", await ShowAsync(Aodh, "enemies"));
    }

    [Fact]
    public async Task A_fili_cannot_be_embedded()
    {
        await PlayersAsync(("Fili Dallán", "Envoy", 0, Able));
        Assert.Contains("needs a court", await _game.DispatchOrderAsync(Aodh, "Dallán", "embed in T3"));
    }

    [Fact]
    public async Task Spies_cannot_hide_in_open_country()
    {
        await PlayersAsync(("Spy Dub", "Spy", 0, Able));
        Assert.Contains("*embed in T3 X*", await _game.DispatchOrderAsync(Aodh, "Dub", "embed in T3 Wilds"));
    }

    [Fact]
    public async Task Embedded_spy_reports_who_comes_and_goes()
    {
        await PlayersAsync(("Spy Dub", "Spy", 0, Able));
        await _game.DispatchOrderAsync(Aodh, "Dub", "embed in T3");
        await PassDaysAsync(3.5);
        await _game.DispatchOrderAsync(Niall, "Conall", "move to T4 X");
        await PassDaysAsync(4.5);
        Assert.Contains(_inbox.For(Aodh), m => m.Contains("*Spy Dub*") && m.Contains("General Conall of T2 (on the road to T4 X) is passing through T3 X"));
        Assert.DoesNotContain(_inbox.For(Niall), m => m.Contains("Dub"));
    }

    [Theory]
    [InlineData(10, 1, true)]  // a sharp hunter against a clumsy spy
    [InlineData(1, 10, false)] // and the reverse
    public async Task Attributes_decide_whether_a_spy_is_rooted_out(int hunter, int spy, bool caught)
    {
        _dice.Luck = 0.12;
        await PlayersAsync(("Spy Dub", "Spy", 0, new(spy, spy, spy, 5, "")), ("Spy Lom", "Spy", 2, new(hunter, hunter, hunter, 5, "")));
        await _game.DispatchOrderAsync(Niall, "Lom", "root out the enemy spies");
        await _game.DispatchOrderAsync(Aodh, "Dub", "go to King Niall and spy");
        await PassDaysAsync(3.5);
        Assert.Equal(caught, Get("Spy Dub")!.State.Caught);
    }

    [Fact]
    public async Task Near_misses_bring_the_hunter_closer()
    {
        _dice.Luck = 0.18;
        await PlayersAsync(("Spy Dub", "Spy", 0, Able), ("Spy Lom", "Spy", 2, Able));
        await _game.DispatchOrderAsync(Aodh, "Dub", "go to King Niall and spy");
        await PassDaysAsync(3.5);
        Assert.False(Get("Spy Dub")!.State.Caught);
        Assert.Contains(_inbox.For(Niall), m => m.Contains("getting closer"));
        await StartAsync();
        await PassDaysAsync(1);
        Assert.True(Get("Spy Dub")!.State.Caught);
    }

    [Fact]
    public async Task Generals_have_character_sheets_that_survive_a_restart()
    {
        await PlayersAsync();
        var hired = await _game.RecruitGeneralAsync(Aodh, "Fergus");
        Assert.Contains("Charisma", hired);
        var before = (await ShowAsync(Aodh, "general Fergus"), await ShowAsync(Niall, "general Conall")); // Conall was saved without one
        Assert.Contains(_state.Entities.Get<General>("General Conall")!.Sheet.Background, before.Item2);
        await StartAsync();
        Assert.Equal(before, (await ShowAsync(Aodh, "general Fergus"), await ShowAsync(Niall, "general Conall")));
    }

    [Fact]
    public async Task Sheets_saved_under_the_old_attribute_names_still_load()
    {
        await PlayersAsync();
        await LogAsync("EntityRegistered", new { Id = "Spy Old", EntityType = "Spy", FactionId = "T0", LocationName = "T0 X",
            Sheet = new { Eloquence = 7, Guile = 6, Wits = 5, Loyalty = 4, Background = "Old." } });
        await StartAsync();
        var sheet = Get("Spy Old")!.Sheet;
        Assert.Equal((7, 6, 5, 4, "Old."), (sheet.Charisma, sheet.Guile, sheet.Intelligence, sheet.Loyalty, sheet.Background));
        // They get the rest once, and it stays the same.
        Assert.InRange(sheet.Ambition, 1, 10);
        Assert.NotEmpty(sheet.Personality);
        await StartAsync();
        Assert.Equal(sheet, Get("Spy Old")!.Sheet);
    }

    [Fact]
    public async Task Soldiers_seize_messages_and_the_sender_learns_who_did_it()
    {
        await PlayersAsync();
        var reply = await _game.DispatchOrderAsync(Niall, "Conall", "intercept messengers at T3");
        Assert.Contains("act of war", reply);
        await PassDaysAsync(1.5);
        await StartAsync(); // the standing order survives
        _dice.Luck = 0;
        await _game.SendLetterAsync(Aodh, "King Brian", "Strike at midsummer");
        await PassDaysAsync(3.5);
        await StartAsync(); // and so does the loss of the letter
        await PassDaysAsync(8);
        Assert.DoesNotContain(_inbox.For(Brian), m => m.Contains("midsummer"));
        Assert.Single(_inbox.For(Niall), m => m.Contains("from King Aodh to King Brian") && m.Contains("Strike at midsummer"));
        Assert.Single(_inbox.For(Aodh), m => m.Contains("General Conall of T2 stopped me by force at T3 X"));
        Assert.DoesNotContain(await _store.LoadPendingEventsAsync(), p => p.EventType is nameof(MessengerPassesEvent) or nameof(MessengerArrivesEvent));
    }

    [Fact]
    public async Task A_messenger_who_escapes_names_the_soldiers_who_chased_them()
    {
        await PlayersAsync();
        await _game.DispatchOrderAsync(Niall, "Conall", "intercept messengers at T3");
        await PassDaysAsync(1.5);
        await _game.SendLetterAsync(Aodh, "King Brian", "Strike at midsummer");
        await PassDaysAsync(3.5);
        await StartAsync();
        await PassDaysAsync(1);
        Assert.Contains(_inbox.For(Brian), m => m.Contains("Strike at midsummer") && m.Contains("got away from General Conall of T2 at T3 X"));
    }

    [Theory]
    [InlineData("intercept King Brian's messengers at T3", true)] // someone else's messengers
    [InlineData("intercept messengers from Aodh at T3", false)]
    [InlineData("let no messengers pass at T3", false)]
    public async Task Soldiers_only_stop_the_rulers_they_were_told_to(string order, bool arrives)
    {
        await PlayersAsync();
        await _game.DispatchOrderAsync(Niall, "Conall", order);
        await PassDaysAsync(1.5);
        _dice.Luck = 0;
        await _game.SendLetterAsync(Aodh, "King Brian", "Strike at midsummer");
        await PassDaysAsync(5);
        Assert.Equal(arrives, _inbox.For(Brian).Any(m => m.Contains("midsummer")));
    }

    [Theory]
    [InlineData("let messengers pass")]
    [InlineData("stop intercepting messengers")]
    [InlineData("move to T2")]
    public async Task Soldiers_can_be_called_off(string order)
    {
        await PlayersAsync();
        await _game.DispatchOrderAsync(Niall, "Conall", "intercept messengers");
        await _game.DispatchOrderAsync(Niall, "Conall", order);
        await PassDaysAsync(0.5);
        _dice.Luck = 0;
        await _game.SendLetterAsync(Aodh, "King Brian", "Strike at midsummer");
        await PassDaysAsync(5);
        Assert.Contains(_inbox.For(Brian), m => m.Contains("midsummer"));
    }

    [Theory]
    [InlineData("intercept messengers from King Nobody at T3")]
    [InlineData("intercept Nobody's messengers at T3")]
    [InlineData("intercept all messengers except King Aodh's at T3")]
    [InlineData("intercept messengers at Nowhere")]
    [InlineData("do not let messengers pass at T3")]
    public async Task Unclear_orders_to_stop_messengers_are_refused(string order)
    {
        await PlayersAsync();
        Assert.DoesNotContain("Order dispatched", await _game.DispatchOrderAsync(Niall, "Conall", order));
    }

    [Fact]
    public async Task Two_blockades_on_one_road_come_to_an_end()
    {
        await PlayersAsync();
        await RegisterAsync("General Fergus", "General", 0);
        await StartAsync();
        await _game.DispatchOrderAsync(Niall, "Conall", "intercept messengers at T1");
        await _game.DispatchOrderAsync(Aodh, "Fergus", "intercept messengers at T1");
        await PassDaysAsync(2);
        _dice.Luck = 0;
        await _game.SendLetterAsync(Brian, "King Aodh", "Peace?");
        await _game.SendLetterAsync(Aodh, "King Brian", "War!");
        await PassDaysAsync(30);
        Assert.DoesNotContain(await _store.LoadPendingEventsAsync(), p => p.EventType is nameof(MessengerPassesEvent) or nameof(MessengerArrivesEvent));
    }

    [Fact]
    public async Task Unpaid_agents_stop_work_and_say_so_once()
    {
        await PlayersAsync(("Fili Dallán", "Envoy", 0, Able));
        await SilverAsync("T0", 6);
        await StartAsync();
        await _game.DispatchOrderAsync(Aodh, "Dallán", "go to King Niall and spy"); // 5 a day against 1 of rent
        await PassDaysAsync(12);
        Assert.Single(_inbox.For(Aodh), m => m.Contains("silver has run out"));
        Assert.DoesNotContain(_inbox.For(Aodh), m => m.Contains("From King Niall's seat"));
    }

    [Fact]
    public async Task Restart_keeps_agents_at_work()
    {
        await PlayersAsync(("Fili Dallán", "Envoy", 0, Able));
        await _game.DispatchOrderAsync(Aodh, "Dallán", "go to King Niall and probe");
        await PassDaysAsync(2.5);
        await StartAsync();
        Assert.Equal((Stance.Probe, "T2"), (Get("Fili Dallán")!.State.Stance, Get("Fili Dallán")!.State.PostedTo));
        await PassDaysAsync(5);
        Assert.Contains(_inbox.For(Aodh), m => m.Contains("The treasury holds about"));
        Assert.Single(await _store.LoadPendingEventsAsync(), p => p.EventType == nameof(AgentWorksEvent));
    }

    [Fact]
    public async Task The_mind_reads_the_sheet_and_orders_and_nudges_the_result()
    {
        var mind = new ScriptedMind();
        _mind = mind;
        await PlayersAsync(("Fili Dallán", "Envoy", 0, Able with { Intelligence = 1, Charisma = 1 })); // too dull to learn anything alone
        await _game.DispatchOrderAsync(Aodh, "Dallán", "go to King Niall and listen, and flatter the queen");
        await PassDaysAsync(2.1);
        await Task.Delay(50);
        await PassDaysAsync(4);
        Assert.Contains("flatter the queen", mind.Briefs[0].Instructions);
        Assert.Equal("P2", mind.Briefs[0].HostProvince);
        Assert.Contains(_inbox.For(Aodh), m => m.Contains("The queen likes my verses."));
    }

    [Theory]
    [InlineData("go to King Niall and listen", "King Niall", Stance.Listen)]
    [InlineData("Go to Niall's court, be polite and do not spy", "King Niall", Stance.Courtly)]
    [InlineData("travel to T4 and never listen, just probe", "King Brian", Stance.Probe)]
    [InlineData("spy on King Brian", "King Brian", Stance.Spy)]
    [InlineData("visit King Niall and find out where King Brian is", "King Niall", Stance.Courtly)]
    [InlineData("come home", null, Stance.Home)]
    [InlineData("return to King Aodh", null, Stance.Home)]
    public async Task Orders_are_understood(string text, string? host, Stance stance)
    {
        await PlayersAsync(("Fili Dallán", "Envoy", 0, Able));
        var (order, error) = AgentOrder.Read(_state, Get("Fili Dallán")!, text, null, Stance.Home);
        Assert.Null(error);
        Assert.Equal((host, stance), (order!.Host?.Id, order.Stance));
    }

    [Theory]
    [InlineData("go to King Nobody and listen")]
    [InlineData("listen")]
    [InlineData("juggle")]
    public async Task Orders_that_make_no_sense_are_refused_at_once(string text)
    {
        await PlayersAsync(("Fili Dallán", "Envoy", 0, Able));
        Assert.NotNull(AgentOrder.Read(_state, Get("Fili Dallán")!, text, null, Stance.Home).Error);
    }

    [Fact]
    public void The_minds_answer_is_kept_within_bounds()
    {
        var counsel = ClaudeAgentMind.Read("""{"insight":9,"discretion":-7,"voice":"All *quiet*\n<!channel> here."}""");
        Assert.Equal(new AgentCounsel(2, -2, "All quiet !channel here."), counsel);
    }

    private sealed class ScriptedMind : IAgentMind
    {
        public readonly List<AgentBrief> Briefs = new();
        public Task<AgentCounsel?> ConsiderAsync(AgentBrief brief, DateTime neededBy)
        {
            lock (Briefs) Briefs.Add(brief);
            return Task.FromResult<AgentCounsel?>(new AgentCounsel(2, 0, "The queen likes my verses."));
        }
    }

    // Rolls the middle of every range. Luck decides whether agents are caught: 0 always, 0.99 never.
    private sealed class LoadedDice : Random
    {
        public double Luck = 0.99;
        public override int Next() => 0;
        public override int Next(int max) => max / 2;
        public override double NextDouble() => Luck;
    }

    private sealed class TestClock : TimeProvider
    {
        public DateTime Now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public override DateTimeOffset GetUtcNow() => new(Now);
    }

    private sealed class Inbox : IGameNotifier
    {
        private readonly List<(string User, string Text)> _messages = new();
        public IEnumerable<string> For(string user) => _messages.Where(m => m.User == user).Select(m => m.Text);
        public Task NotifyAsync(string user, string message) { _messages.Add((user, message)); return Task.CompletedTask; }
    }
}
