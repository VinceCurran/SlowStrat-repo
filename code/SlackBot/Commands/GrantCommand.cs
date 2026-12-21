using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using SlackStrategyGame.GameLogic;

namespace SlackStrategyGame.SlackBot.Commands;

public class GrantCommand : ICommand
{
    private static readonly Regex Form = new(@"^(?:grant|give)\s+(\d+(?:\.\d+)?)\s*(?:oz|ounces?)?\s*(?:of\s+)?(?:silver\s+)?to\s+(.+)$", RegexOptions.IgnoreCase);

    private readonly GameEngine _game;

    public GrantCommand(GameEngine game) => _game = game;

    public string Help => "grant [amount] to [name]  — send silver by messenger to one of your people, or to another ruler\n  e.g. grant 5 to Lord Cathal";

    public bool Matches(string text) =>
        text.StartsWith("grant", System.StringComparison.OrdinalIgnoreCase) || text.StartsWith("give ", System.StringComparison.OrdinalIgnoreCase);

    public bool Fits(string text) => Form.IsMatch(text.Trim());

    public Task<string> ExecuteAsync(string userId, string text) =>
        Form.Match(text.Trim()) is { Success: true } m && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var amount)
            ? _game.GrantAsync(userId, m.Groups[2].Value.Trim(), amount)
            : Task.FromResult("Usage: grant [amount] to [name]  e.g. grant 5 to Lord Cathal");
}
