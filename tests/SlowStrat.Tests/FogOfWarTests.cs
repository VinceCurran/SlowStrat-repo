using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using SlackStrategyGame.GameLogic;
using SlackStrategyGame.SlackBot.Commands;
using Xunit;

namespace SlowStrat.Tests;

// A straight road of five places, one day apart: T0 X - T1 X - T2 X - T3 X - T4 X.
public class FogOfWarTests
{
    private const string Aodh = "U1", Niall = "U2";

    private readonly TestClock _time = new();
    private readonly InMemoryEventStore _store = new();
    private readonly Inbox _inbox = new();
    private GameState _state = null!;
    private GameEngine _game = null!;

    private async Task StartAsync()
    {
        var tuatha = string.Join(",", Enumerable.Range(0, 5).Select(i =>
            $$"""{"name":"P{{i}}","abbrev":"P{{i}}","row":0,"col":{{i}},"tuatha":[{"name":"T{{i}}","trichaCeata":[{"name":"T{{i}} X"}]}]}"""));
        var borders = string.Join(",", Enumerable.Range(0, 4).Select(i => $$"""{"from":"T{{i}} X","to":"T{{i + 1}} X"}"""));
        _state = new GameState(MapLoader.LoadFromJson($$"""{"name":"Road","provinces":[{{tuatha}}],"borders":[{{borders}}]}"""),
            new GameClock(1, _time));
        _game = new GameEngine(_state, _inbox, _store, dice: new QuietDice());
        await _game.InitializeAsync();
    }

    // Seats are handed out at random, so put the players where the test needs them through the log.
    private async Task TwoPlayersAsync(int aodhAt = 0, int niallAt = 4)
    {
        await RegisterAsync("King Aodh", "King", aodhAt, aodhAt, Aodh);
        await RegisterAsync("General Conall", "General", aodhAt, aodhAt);
        await RegisterAsync("King Niall", "King", niallAt, niallAt, Niall);
        await RegisterAsync("General Brian", "General", niallAt, niallAt);
        await StartAsync();
    }

    private Task RegisterAsync(string id, string type, int faction, int at, string? user = null) =>
        _store.AppendFiredAsync(new PersistedEvent
        {
            OccurredAt = _time.Now, EventType = "EntityRegistered",
            Payload = JsonSerializer.Serialize(new { Id = id, EntityType = type, FactionId = $"T{faction}", LocationName = $"T{at} X", SlackUserId = user })
        });

    private async Task PassDaysAsync(double days)
    {
        for (var hours = days * 24; hours > 0; hours--)
        {
            _time.Now += TimeSpan.FromHours(Math.Min(1, hours));
            await _game.ProcessDueEventsAsync();
        }
    }

    // Everything still to come, apart from the characters' own next day.
    private async Task<IEnumerable<PendingEvent>> PendingAsync() =>
        (await _store.LoadPendingEventsAsync()).Where(e => e.EventType != nameof(NpcThinksEvent));

    private Task<string> ShowAsync(string user, string what) => new ShowCommand(_state, _game).ExecuteAsync(user, "show " + what);

    [Fact]
    public async Task Own_general_is_shown_where_they_last_reported_until_word_gets_home()
    {
        await TwoPlayersAsync();
        await _game.DispatchOrderAsync(Aodh, "Conall", "move to T2 X");
        await PassDaysAsync(2.5);

        Assert.Equal("T2 X", _state.Entities.Get("General Conall")!.Location.Name);
        Assert.Contains("at T0 X", await ShowAsync(Aodh, "generals"));
        Assert.Contains("bound for T2 X", await ShowAsync(Aodh, "generals"));
        Assert.DoesNotContain(_inbox.For(Aodh), m => m.Contains("I have arrived"));

        await PassDaysAsync(2);
        Assert.Contains("at T2 X", await ShowAsync(Aodh, "generals"));
        Assert.Contains(_inbox.For(Aodh), m => m.Contains("I have arrived at T2 X") && m.Contains("sent 2 game-days ago"));
    }

    [Fact]
    public async Task Units_that_meet_both_report_home_and_nobody_else_learns_of_it()
    {
        await TwoPlayersAsync();
        await _game.DispatchOrderAsync(Aodh, "Conall", "move to T2 X");
        await PassDaysAsync(3);
        Assert.Contains("None of your people", await ShowAsync(Aodh, "enemies"));

        await _game.DispatchOrderAsync(Niall, "Brian", "move to T1 X");
        await PassDaysAsync(2.5); // Brian reaches T2 after 2 days; both messengers are still riding
        Assert.Contains("None of your people", await ShowAsync(Aodh, "enemies"));

        await PassDaysAsync(2);
        Assert.Contains(_inbox.For(Aodh), m => m.Contains("General Brian of T4 (on the road to T1 X) is passing through T2 X"));
        Assert.Contains("General Brian", await ShowAsync(Aodh, "enemies"));
        Assert.Contains("!", await ShowAsync(Aodh, "map"));
        Assert.Contains(_inbox.For(Niall), m => m.Contains("I am passing through T2 X") && m.Contains("I see here: General Conall of T0"));
        Assert.Contains("General Conall", await ShowAsync(Niall, "enemies"));
    }

    [Fact]
    public async Task Units_going_opposite_ways_on_the_same_road_meet()
    {
        await TwoPlayersAsync(0, 1);
        await _game.DispatchOrderAsync(Aodh, "Conall", "move to T1 X");
        await PassDaysAsync(0.5);
        await _game.DispatchOrderAsync(Niall, "Brian", "move to T0 X");
        await PassDaysAsync(3);
        Assert.Contains("General Brian", await ShowAsync(Aodh, "enemies"));
        Assert.Contains("General Conall", await ShowAsync(Niall, "enemies"));
    }

    [Fact]
    public async Task King_sees_a_rival_at_their_own_seat_at_once()
    {
        await TwoPlayersAsync(0, 1);
        await _game.DispatchOrderAsync(Aodh, "Conall", "move to T1 X");
        await PassDaysAsync(1.1);
        Assert.Contains(_inbox.For(Niall), m => m.StartsWith(":eyes:") && m.Contains("General Conall of T0 has arrived at T1 X"));
        Assert.Contains("at T1 X", await ShowAsync(Niall, "enemies"));
    }

    [Fact]
    public async Task Garrison_reports_a_rival_leaving()
    {
        await TwoPlayersAsync(0, 1);
        await _game.DispatchOrderAsync(Aodh, "Conall", "move to T1 X");
        await PassDaysAsync(2);
        await _game.DispatchOrderAsync(Niall, "Brian", "move to T3 X");
        await PassDaysAsync(1.5);
        Assert.Contains(_inbox.For(Aodh), m => m.Contains("General Brian of T1 (on the road to T2 X) has set out from T1 X"));
    }

    [Fact]
    public async Task Orders_go_by_the_last_report_and_the_messenger_follows()
    {
        await TwoPlayersAsync();
        await _game.DispatchOrderAsync(Aodh, "Conall", "move to T3 X");
        await PassDaysAsync(3.5); // at T3, but the king only knows of the departure from T0
        var reply = await _game.DispatchOrderAsync(Aodh, "Conall", "report");
        Assert.Contains("T0 X", reply);
        Assert.Contains("in 0.0 game-days", reply);
        Assert.DoesNotContain("T3 X", reply);

        await PassDaysAsync(6.5); // 3 days out, 3 back
        Assert.Contains(_inbox.For(Aodh), m => m.Contains("I am at T3 X, awaiting your orders"));
    }

    [Fact]
    public async Task New_order_replaces_the_old_march()
    {
        await TwoPlayersAsync();
        await _game.DispatchOrderAsync(Aodh, "Conall", "move to T4 X");
        await PassDaysAsync(0.5);
        await _game.DispatchOrderAsync(Aodh, "Conall", "move to T0 X"); // caught on the first leg
        await PassDaysAsync(10);
        Assert.Equal("T0 X", _state.Entities.Get("General Conall")!.Location.Name);
        Assert.Empty(await PendingAsync());
        Assert.DoesNotContain(_inbox.For(Aodh), m => m.Contains("arrived at T4"));
    }

    [Fact]
    public async Task Restart_keeps_marches_reports_in_transit_and_what_each_king_knows()
    {
        await TwoPlayersAsync();
        await _game.DispatchOrderAsync(Aodh, "Conall", "move to T2 X");
        await _game.DispatchOrderAsync(Niall, "Brian", "move to T2 X");
        await PassDaysAsync(1.5);
        await StartAsync(); // mid-march
        await PassDaysAsync(1);
        await StartAsync(); // reports of the meeting are on the road
        Assert.Contains("None of your people", await ShowAsync(Aodh, "enemies"));
        await PassDaysAsync(2);
        var before = (await ShowAsync(Aodh, "enemies"), await ShowAsync(Aodh, "generals"), await ShowAsync(Niall, "map"));
        Assert.Contains("General Brian", before.Item1);
        await StartAsync();
        Assert.Equal(before, (await ShowAsync(Aodh, "enemies"), await ShowAsync(Aodh, "generals"), await ShowAsync(Niall, "map")));
        Assert.Empty(await PendingAsync());
    }

    [Fact]
    public async Task Downtime_does_not_delay_marches_or_misdate_reports()
    {
        await TwoPlayersAsync();
        await _game.DispatchOrderAsync(Aodh, "Conall", "move to T2 X");
        await _game.ProcessDueEventsAsync();
        _time.Now += TimeSpan.FromDays(4.5); // the bot was off
        await StartAsync();
        await _game.ProcessDueEventsAsync();
        Assert.Contains("last word 2.5 game-days ago) at T2 X", await ShowAsync(Aodh, "generals"));
    }

    [Fact]
    public async Task Rival_units_cannot_be_ordered_or_probed()
    {
        await TwoPlayersAsync();
        Assert.Equal(
            (await _game.DispatchOrderAsync(Aodh, "General Nobody", "report")).Replace("Nobody", "Brian"),
            (await _game.DispatchOrderAsync(Aodh, "General Brian", "report")).Replace("Nobody", "Brian"));
        Assert.DoesNotContain("Brian", await ShowAsync(Aodh, "tc T4 X"));
    }

    [Fact]
    public async Task Games_saved_before_fog_of_war_still_load()
    {
        await RegisterAsync("King Aodh", "King", 0, 0, Aodh);
        await RegisterAsync("General Conall", "General", 0, 0);
        await _store.AppendFiredAsync(new PersistedEvent
        {
            OccurredAt = _time.Now, EventType = "EntityArrived",
            Payload = """{"EntityId":"General Conall","DestinationRegionName":"T1 X"}"""
        });
        for (var i = 3; i <= 4; i++) // the old bug: two marches at once
            await _store.SavePendingAsync(new PendingEvent
            {
                Id = $"old{i}", ScheduledTime = _time.Now.AddDays(i), EventType = nameof(EntityArrivesEvent),
                Payload = JsonSerializer.Serialize(new { Id = $"old{i}", TargetEntityId = "General Conall", DestinationRegionName = $"T{i} X", ScheduledTime = _time.Now.AddDays(i) })
            });
        await StartAsync();
        Assert.Contains("at T1 X", await ShowAsync(Aodh, "generals"));
        await PassDaysAsync(9);
        Assert.Contains("at T4 X", await ShowAsync(Aodh, "generals"));
        Assert.Empty(await PendingAsync());
    }

    // Nobody does anything on their own.
    private sealed class QuietDice : Random
    {
        public override double NextDouble() => 0.99;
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
