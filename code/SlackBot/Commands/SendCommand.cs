using System.Threading.Tasks;
using SlackStrategyGame.GameLogic;

namespace SlackStrategyGame.SlackBot.Commands;

// The only way players talk to each other, or to their own people: a letter carried by a messenger who has to ride there.
public class SendCommand : ICommand
{
    private readonly GameEngine _game;

    public SendCommand(GameEngine game) => _game = game;

    public string Help => "send [name]: [message]  — send a letter to another ruler, or to one of your own people\n  e.g. send King Niall: Shall we march on Leinster together?\n  e.g. send Lord Cathal: I have heard your complaint, and I rule for you";

    public bool Matches(string text) =>
        text.StartsWith("send ", System.StringComparison.OrdinalIgnoreCase);

    public bool Fits(string text) => text.IndexOf(':') > "send ".Length;

    public Task<string> ExecuteAsync(string userId, string text)
    {
        var rest = text["send ".Length..].Trim();
        foreach (var prefix in new[] { "messenger to ", "a messenger to ", "letter to ", "to " })
        {
            if (rest.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase))
            {
                rest = rest[prefix.Length..].Trim();
                break;
            }
        }

        var sep = rest.IndexOf(':');
        if (sep <= 0)
            return Task.FromResult("Usage: send [ruler]: [message]  e.g. send King Niall: Shall we march on Leinster together?");

        return _game.SendLetterAsync(userId, rest[..sep].Trim(), rest[(sep + 1)..].Trim());
    }
}
