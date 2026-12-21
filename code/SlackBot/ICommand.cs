using System.Threading.Tasks;

namespace SlackStrategyGame.SlackBot;

public interface ICommand
{
    bool Matches(string text);

    // Whether text that matches is also in the command's exact form. "show me my generals" starts like a
    // command, but it is plain English.
    bool Fits(string text) => true;

    Task<string> ExecuteAsync(string userId, string text);
    string Help { get; }
}
