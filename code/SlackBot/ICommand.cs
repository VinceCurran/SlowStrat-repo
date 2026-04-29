using System.Threading.Tasks;

namespace SlackStrategyGame.SlackBot;

public interface ICommand
{
    bool Matches(string text);
    Task<string> ExecuteAsync(string userId, string text);
    string Help { get; }
}
