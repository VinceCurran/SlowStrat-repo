using System.Text.RegularExpressions;
using System.Threading.Tasks;
using SlackStrategyGame.GameLogic;

namespace SlackStrategyGame.SlackBot.Commands;

public class RecruitCommand : ICommand
{
    private static readonly Regex Form = new(@"^recruit\s+(?:general|fili|envoy|diplomat|poet|spy)\s+(?!called\b|named\b|to\b|for\b)\S", RegexOptions.IgnoreCase);

    private readonly GameEngine _game;

    private static readonly (string Word, EntityType Type)[] Agents =
    [
        ("fili", EntityType.Envoy), ("envoy", EntityType.Envoy), ("diplomat", EntityType.Envoy), ("poet", EntityType.Envoy),
        ("spy", EntityType.Spy)
    ];

    public RecruitCommand(GameEngine game) => _game = game;

    public string Help => "recruit general [name]  — raise your general\n  e.g. recruit general Aodh\n" +
        "recruit fili [name]  — hire a poet to serve as your envoy at rival courts\n" +
        "recruit spy [name]  — hire a spy, to embed at a court or settlement, or to root out enemy spies at home";

    public bool Matches(string text) =>
        text.StartsWith("recruit", System.StringComparison.OrdinalIgnoreCase);

    public bool Fits(string text) => Form.IsMatch(text.Trim());

    public async Task<string> ExecuteAsync(string userId, string text)
    {
        var sub = text.Trim();
        if (sub.StartsWith("recruit", System.StringComparison.OrdinalIgnoreCase))
            sub = sub.Substring("recruit".Length).Trim();

        if (sub.StartsWith("general ", System.StringComparison.OrdinalIgnoreCase))
        {
            var name = sub.Substring("general ".Length).Trim();
            return await _game.RecruitGeneralAsync(userId, name);
        }

        foreach (var (word, type) in Agents)
            if (sub.StartsWith(word + " ", System.StringComparison.OrdinalIgnoreCase))
                return await _game.RecruitAgentAsync(userId, type, sub[(word.Length + 1)..]);

        return "Usage: recruit general [name], recruit fili [name] or recruit spy [name]  e.g. recruit fili Dallán";
    }
}
