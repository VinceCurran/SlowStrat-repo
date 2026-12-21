using System.Threading.Tasks;
using SlackStrategyGame.GameLogic;

namespace SlackStrategyGame.SlackBot.Commands;

public class OrderCommand : ICommand
{
    private readonly GameEngine _game;

    public OrderCommand(GameEngine game) => _game = game;

    public string Help => "order [recipient] to [message]  — send an order by messenger to one of your generals\n  e.g. order General Alex to move to Clann Cholmáin\n  (a tuath's name means its central tricha cét; accents are optional)\n  order General Alex to report  — have them write back with where they are and who they see\n  order General Alex to report on Lord Cathal  — ask what they make of someone. They may be wrong, or lying\n  order Lord Cathal to come to court  — bring them to your seat, where you can *judge* them yourself\n  order General Alex to intercept messengers at Uí Maine  — stop messengers by force (add *from King Niall* to stop only his).\n  An act of aggression: their ruler will hear who did it. End it with *let messengers pass*\n" +
        "order Fili Dallán to go to King Niall and listen  — send a fili or spy to a rival's seat. Say how bold to be:\n  courtly (fili only), listen, probe or spy. Bring them back with *come home*\n" +
        "order Spy Dub to embed in Uí Maine  — have a spy live in a settlement and intercept messengers there";

    public bool Matches(string text) =>
        text.StartsWith("order ", System.StringComparison.OrdinalIgnoreCase) ||
        text.StartsWith("/order ", System.StringComparison.OrdinalIgnoreCase);

    public bool Fits(string text) =>
        text.IndexOf(" to ", System.StringComparison.OrdinalIgnoreCase) > "order ".Length;

    public async Task<string> ExecuteAsync(string userId, string text)
    {
        var normalized = text.TrimStart('/').Trim();
        if (normalized.StartsWith("order ", System.StringComparison.OrdinalIgnoreCase))
            normalized = normalized.Substring("order ".Length);

        var sep = normalized.IndexOf(" to ", System.StringComparison.OrdinalIgnoreCase);
        if (sep < 0)
            return "Usage: order [recipient] to [message]  e.g. order General Alex to move to Clann Cholmáin\n  (a tuath's name means its central tricha cét; accents are optional)";

        var recipientId = normalized.Substring(0, sep).Trim();
        var content = normalized.Substring(sep + 4).Trim();

        return await _game.DispatchOrderAsync(userId, recipientId, content);
    }
}
