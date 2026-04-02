using System.Threading.Tasks;

namespace SlackStrategyGame.GameLogic;

public interface IGameNotifier
{
    Task NotifyAsync(string slackUserId, string message);
}
