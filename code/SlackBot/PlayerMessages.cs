using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SlackStrategyGame.GameLogic;

namespace SlackStrategyGame.SlackBot;

// Works out what a player's message means and carries it out. Commands in their exact form run as they
// are. Anything else goes to the interpreter, if there is one, and whatever it makes of it runs through
// the same commands, so plain English can do nothing that typing couldn't.
public class PlayerMessages
{
    private const int MaxCommands = 5, MaxLength = 2000, PerHour = 60;
    private static readonly TimeSpan Remembered = TimeSpan.FromMinutes(15);

    // Hard to take back if the interpreter got it wrong, so the player confirms first.
    private static readonly Regex Risky = new(@"^(?:expel|dismiss)\b|^order .+? to (?!let\b).*\b(?:intercept|messenger|block|seize)", RegexOptions.IgnoreCase);
    private static readonly Regex Yes = new(@"^(?:yes|y|yep|yeah|aye|ok|okay|sure|do it|go ahead)(?:,? please)?[.!]*$", RegexOptions.IgnoreCase);
    private static readonly Regex No = new(@"^(?:no|n|nope|nay|cancel|stop|never ?mind)(?:,? thanks?(?: you)?)?[.!]*$", RegexOptions.IgnoreCase);

    // One player's side of the conversation. Only one message of theirs is handled at a time, in order.
    private sealed class Conversation
    {
        public readonly SemaphoreSlim Turn = new(1, 1);
        public readonly Queue<DateTime> Asked = new();
        public string SoFar = "";
        public IReadOnlyList<string> Unconfirmed = [];
        public DateTime At;
    }

    private readonly IReadOnlyList<ICommand> _commands;
    private readonly GameState _state;
    private readonly GameEngine _game;
    private readonly IInterpreter? _interpreter;
    private readonly ConcurrentDictionary<string, Conversation> _conversations = new();

    public PlayerMessages(IEnumerable<ICommand> commands, Commands.HelpCommand help, GameState state, GameEngine game, IInterpreter? interpreter = null)
    {
        help.SetCommands(commands);
        _commands = commands.Append(help).ToList();
        _state = state;
        _game = game;
        _interpreter = interpreter;
    }

    public bool IsCommand(string text) => _commands.Any(c => c.Matches(Trim(text)));

    public async Task<string> AnswerAsync(string userId, string text)
    {
        var talk = _conversations.GetOrAdd(userId, _ => new Conversation());
        await talk.Turn.WaitAsync();
        try { return await AnswerAsync(talk, userId, Trim(text)); }
        finally { talk.Turn.Release(); }
    }

    private static string Trim(string text) => text.TrimStart('/').Trim();

    private async Task<string> AnswerAsync(Conversation talk, string userId, string text)
    {
        var unconfirmed = talk.Unconfirmed;
        var soFar = talk.SoFar;
        if (DateTime.UtcNow - talk.At > Remembered) (unconfirmed, soFar) = ([], "");
        (talk.Unconfirmed, talk.SoFar) = ([], "");

        if (unconfirmed.Count > 0 && Yes.IsMatch(text)) return await RunAsync(userId, unconfirmed);
        if (unconfirmed.Count > 0 && No.IsMatch(text)) return "Very well. Nothing was done.";

        var command = _commands.FirstOrDefault(c => c.Matches(text));
        if (command != null && (_interpreter == null || command.Fits(text))) return await command.ExecuteAsync(userId, text);

        if (_interpreter != null)
        {
            if (text.Length > MaxLength) return $"That is too long for me to follow. Keep it under {MaxLength} characters, or use a command: type *help* for the list.";
            if (WithinLimit(talk) && await InterpretAsync(talk, userId, soFar, WebUtility.HtmlDecode(text)) is { } answer) return answer;
        }

        // The command's own reply says how it should be typed.
        if (command != null) return await command.ExecuteAsync(userId, text);
        return "Unknown command. Type *help* for a full list, or try:\n" +
               string.Join("\n", _commands.Select(c => "• " + c.Help.Split('\n')[0]));
    }

    private static bool WithinLimit(Conversation talk)
    {
        while (talk.Asked.TryPeek(out var oldest) && oldest < DateTime.UtcNow.AddHours(-1)) talk.Asked.Dequeue();
        if (talk.Asked.Count >= PerHour) return false;
        talk.Asked.Enqueue(DateTime.UtcNow);
        return true;
    }

    private async Task<string?> InterpretAsync(Conversation talk, string userId, string soFar, string text)
    {
        var known = await _game.ReadAsync(() => Known(userId));
        if (await _interpreter!.ReadAsync(Manual(), known, soFar, text) is not { } reading) return null;

        if (reading.Commands.Count == 0)
        {
            if (reading.Reply.Length == 0) return null;
            Remember(talk, soFar, text, reading.Reply);
            return reading.Reply;
        }
        // All or nothing: half of what they asked for could be worse than none of it.
        if (reading.Commands.Count > MaxCommands || !reading.Commands.All(Understood)) return null;

        if (reading.Commands.Any(c => Risky.IsMatch(c)))
        {
            var question = $"Do you mean this?\n{Quote(reading.Commands)}\nSay *yes* to go ahead, or tell me what you meant.";
            Remember(talk, soFar, text, question);
            talk.Unconfirmed = reading.Commands;
            return question;
        }
        Remember(talk, "", text, "Done: " + string.Join("; ", reading.Commands));
        return await RunAsync(userId, reading.Commands);
    }

    private static void Remember(Conversation talk, string soFar, string text, string reply)
    {
        // Enough for a question or two back and forth.
        var lines = (soFar + $"\nPlayer: {text}\nGame: {reply}").Trim();
        talk.SoFar = lines.Length > MaxLength * 2 ? lines[^(MaxLength * 2)..] : lines;
        talk.At = DateTime.UtcNow;
    }

    private bool Understood(string text) => _commands.FirstOrDefault(c => c.Matches(text))?.Fits(text) == true;

    // Says what it took the message to mean, so the player can spot a mistake and learn the commands.
    private async Task<string> RunAsync(string userId, IReadOnlyList<string> commands)
    {
        var results = new List<string>();
        foreach (var text in commands)
            results.Add($"{Quote([text])}\n{await _commands.First(c => c.Matches(text)).ExecuteAsync(userId, text)}");
        return string.Join("\n\n", results);
    }

    private static string Quote(IEnumerable<string> commands) => string.Join("\n", commands.Select(c => $"> _{c}_"));

    // ── What the interpreter is told ─────────────────────────────────────────

    // The same for every player.
    private string Manual() =>
        string.Join("\n\n", _commands.Select(c => c.Help)) +
        "\n\nPlaces, by province. Each tuath is followed by its tricha cét:\n" +
        string.Join("\n", _state.Map.AllProvinces.Select(p =>
            $"{p.Name}: {string.Join("; ", p.Tuatha.Select(t => $"{t.Name} ({string.Join(", ", t.TrichaCeata.Select(r => r.Name))})"))}"));

    // Only what this player could see for themselves with the show commands. Reports and letters are left
    // out, because other players write some of those.
    private string Known(string userId)
    {
        var viewer = MapViewer.For(_state, userId);
        var rulers = "Rulers: " + List(_state.Entities.AllOf<King>().Where(k => k.SlackUserId != GameEngine.NoPlayer)
            .Select(k => $"{k.Id} of {k.FactionId}, seat at {k.Location.Name}"));
        if (_game.FindKingForUser(userId) is not { } king)
            return "The player doesn't rule a kingdom yet, and has to join first.\n" + rulers;

        return $"The player is {king.Id} of {king.FactionId}, seat at {king.Location.Name}, with {_state.Silver.Balance(king.FactionId):0} oz of silver.\n" +
               "Their people, and where each last reported from: " +
               List(viewer.OwnForces.Where(s => s.SubjectType is not (EntityType.King or EntityType.Messenger)).Select(s => $"{s.SubjectId} at {s.RegionName}")) + "\n" +
               rulers + "\n" +
               "Rivals their people have seen: " + List(viewer.Rivals.Select(s => $"{s.SubjectId} of {s.FactionId} at {s.RegionName}"));
    }

    private static string List(IEnumerable<string> items) => string.Join("; ", items) is { Length: > 0 } list ? list : "none";
}
