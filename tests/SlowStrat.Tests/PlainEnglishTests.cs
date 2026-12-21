using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SlackStrategyGame.GameLogic;
using SlackStrategyGame.SlackBot;
using SlackStrategyGame.SlackBot.Commands;
using Xunit;

namespace SlowStrat.Tests;

public class PlainEnglishTests
{
    private const string Aodh = "U1", Niall = "U2";
    private readonly ScriptedInterpreter _claude = new();
    private GameState _state = null!;
    private GameEngine _game = null!;
    private PlayerMessages _messages = null!;

    private async Task StartAsync(bool withClaude = true)
    {
        _state = new GameState(MapLoader.LoadFromJson("""
            {"name":"Test","provinces":[
              {"name":"P0","abbrev":"P0","row":0,"col":0,"tuatha":[{"name":"Mide","trichaCeata":[{"name":"Mide Lár"},{"name":"Mide Thoir"}]}]},
              {"name":"P1","abbrev":"P1","row":0,"col":1,"tuatha":[{"name":"Brega","trichaCeata":[{"name":"Brega Lár"}]}]}],
             "borders":[{"from":"Mide Lár","to":"Mide Thoir"},{"from":"Mide Thoir","to":"Brega Lár"}]}
            """), new GameClock());
        _game = new GameEngine(_state, new Silence(), new InMemoryEventStore(), dice: new Random(1));
        await _game.InitializeAsync();
        ICommand[] commands = [new JoinCommand(_game), new OrderCommand(_game), new SendCommand(_game), new GrantCommand(_game),
            new JudgeCommand(_game), new RecruitCommand(_game), new DismissCommand(_game), new ExpelCommand(_game), new ShowCommand(_state, _game)];
        _messages = new PlayerMessages(commands, new HelpCommand(), _state, _game, withClaude ? _claude : null);
        await SayAsync("join Aodh");
        await SayAsync("recruit general Conall");
    }

    private Task<string> SayAsync(string text) => _messages.AnswerAsync(Aodh, text);
    private double Silver => _state.Silver.Balance(_game.FindKingForUser(Aodh)!.FactionId);

    [Fact]
    public async Task Exact_commands_never_reach_the_interpreter()
    {
        await StartAsync();
        foreach (var text in new[] { "show generals", "/show tuath Mide", "show route to Brega", "help", "order General Conall to report",
                                     "send General Conall: Well met", "grant 1 to General Conall", "recruit fili Dallán", "show nothing: x"[..12] })
            await SayAsync(text);
        Assert.Equal(["show nothing"], _claude.Asked.Select(a => a.Message));
    }

    [Theory]
    [InlineData("give Conall 5 silver"), InlineData("show me my generals"), InlineData("send word to Conall that he did well")]
    [InlineData("order Conall home"), InlineData("recruit a spy called Dub"), InlineData("where is everybody?")]
    public async Task Everything_else_does(string text)
    {
        await StartAsync();
        _claude.Answers.Enqueue(new Reading(["show generals"], ""));
        var reply = await SayAsync(text);
        Assert.Equal(text, _claude.Asked.Single().Message);
        Assert.Contains("show generals", reply); // what it took the message to mean
        Assert.Contains("General Conall", reply);
    }

    [Fact]
    public async Task Several_commands_run_in_order()
    {
        await StartAsync();
        var before = Silver;
        _claude.Answers.Enqueue(new Reading(["grant 5 to General Conall", "send General Conall: You did well"], ""));
        var reply = await SayAsync("Conall did well, give him 5 oz and tell him so");
        Assert.Equal(before - 5, Silver, 1);
        Assert.Matches(@"(?s)_grant 5 to General Conall_.*with 5 oz.*_send General Conall: You did well_.*messenger", reply);
    }

    [Fact]
    public async Task Nothing_runs_unless_every_command_is_in_its_exact_form()
    {
        await StartAsync();
        var before = Silver;
        _claude.Answers.Enqueue(new Reading(["grant 5 to General Conall", "conquer Ireland"], ""));
        Assert.StartsWith("Unknown command", await SayAsync("pay Conall and conquer Ireland"));
        _claude.Answers.Enqueue(new Reading(Enumerable.Repeat("grant 1 to General Conall", 6).ToList(), ""));
        Assert.StartsWith("Unknown command", await SayAsync("pay Conall lots"));
        Assert.Equal(before, Silver, 1);
    }

    [Theory]
    [InlineData("yes", true), InlineData("Go ahead.", true), InlineData("no", false), InlineData("show map", false)]
    public async Task Hard_to_undo_commands_wait_for_a_yes(string answer, bool goesAhead)
    {
        await StartAsync();
        await SayAsync("recruit fili Dallán");
        _claude.Answers.Enqueue(new Reading(["dismiss Fili Dallán"], ""));
        Assert.Contains("Do you mean this?", await SayAsync("get rid of that poet"));
        Assert.NotNull(_state.Entities.Get("Fili Dallán"));
        await SayAsync(answer);
        Assert.Equal(goesAhead, _state.Entities.Get("Fili Dallán") == null);
        _claude.Answers.Enqueue(new Reading([], "Yes to what?"));
        Assert.Equal("Yes to what?", await SayAsync("yes")); // it only counts once
    }

    [Theory]
    [InlineData("order General Conall to intercept messengers at Brega", true)]
    [InlineData("order General Conall to block the road at Brega", true)]
    [InlineData("order General Conall to let messengers pass", false)]
    [InlineData("order General Conall to move to Brega", false)]
    [InlineData("expel Fili Dallán", true)]
    [InlineData("send General Conall: Never intercept messengers", false)]
    public async Task Only_risky_commands_need_confirming(string command, bool confirm)
    {
        await StartAsync();
        _claude.Answers.Enqueue(new Reading([command], ""));
        Assert.Equal(confirm, (await SayAsync("you know what to do")).Contains("Do you mean this?"));
    }

    [Fact]
    public async Task A_question_and_its_answer_are_read_together()
    {
        await StartAsync();
        _claude.Answers.Enqueue(new Reading([], "Where should General Conall go?"));
        Assert.Equal("Where should General Conall go?", await SayAsync("move Conall &amp; be quick"));
        _claude.Answers.Enqueue(new Reading(["order General Conall to move to Brega"], ""));
        await SayAsync("Brega");
        Assert.Contains("move Conall & be quick", _claude.Asked[1].SoFar);
        Assert.Contains("Where should General Conall go?", _claude.Asked[1].SoFar);
        Assert.Equal("", _claude.Asked[0].SoFar);
    }

    [Fact]
    public async Task It_is_told_only_what_the_player_knows()
    {
        await StartAsync();
        await _messages.AnswerAsync(Niall, "join Niall");
        await _messages.AnswerAsync(Niall, "recruit general Lorcán");
        await _messages.AnswerAsync(Niall, "recruit spy Dub");
        await SayAsync("what now?");
        var (manual, known) = (_claude.Asked[0].Manual, _claude.Asked[0].Known);
        Assert.Contains("King Aodh", known);
        Assert.Contains("General Conall at", known);
        Assert.Contains("King Niall", known); // who rules where is public
        Assert.DoesNotContain("Lorcán", known + manual);
        Assert.DoesNotContain("Dub", known);
        Assert.Contains("Mide Thoir", manual);
        Assert.Contains("order [recipient] to [message]", manual);

        await _messages.AnswerAsync("U3", "I want to play");
        Assert.Contains("doesn't rule a kingdom yet", _claude.Asked[1].Known);
    }

    [Fact]
    public async Task Without_a_key_or_an_answer_it_works_as_before()
    {
        await StartAsync();
        Assert.StartsWith("Unknown command", await SayAsync("where is everybody?"));
        Assert.StartsWith("Usage: grant", await SayAsync("give Conall 5 silver"));
        await StartAsync(withClaude: false);
        _claude.Asked.Clear();
        Assert.StartsWith("Unknown command", await SayAsync("where is everybody?"));
        Assert.StartsWith("Usage: grant", await SayAsync("give Conall 5 silver"));
        Assert.Empty(_claude.Asked);
    }

    [Fact]
    public async Task One_player_can_only_ask_so_often()
    {
        await StartAsync();
        for (var i = 0; i < 70; i++) await SayAsync("hello there");
        Assert.Equal(60, _claude.Asked.Count);
        await SayAsync(new string('x', 5000));
        await _messages.AnswerAsync(Niall, "hello there");
        Assert.Equal(61, _claude.Asked.Count);
    }

    [Fact]
    public void Its_answer_is_cleaned_up()
    {
        var reading = ClaudeInterpreter.Read("""{"commands":["/order *General Conall* to\nreport",""],"reply":"<!channel> hm"}""");
        Assert.Equal(["order General Conall to report"], reading.Commands);
        Assert.Equal("!channel hm", reading.Reply);
    }

    private sealed class ScriptedInterpreter : IInterpreter
    {
        public readonly List<(string Manual, string Known, string SoFar, string Message)> Asked = new();
        public readonly Queue<Reading> Answers = new();
        public Task<Reading?> ReadAsync(string manual, string known, string soFar, string message)
        {
            Asked.Add((manual, known, soFar, message));
            return Task.FromResult(Answers.TryDequeue(out var answer) ? answer : null);
        }
    }

    private sealed class Silence : IGameNotifier
    {
        public Task NotifyAsync(string user, string message) => Task.CompletedTask;
    }
}
