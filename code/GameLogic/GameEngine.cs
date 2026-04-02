using System;
using System.Linq;
using System.Threading.Tasks;

namespace SlackStrategyGame.GameLogic;

public class GameEngine
{
    private readonly GameState _state;
    private readonly IGameNotifier _notifier;

    public GameEngine(GameState state, IGameNotifier notifier)
    {
        _state = state;
        _notifier = notifier;
        SeedInitialState();
    }

    private void SeedInitialState()
    {
        var berlin = _state.Map.GetRegion("Berlin")!;

        // Placeholder SlackUserId — replaced when a real player registers
        var king = new King("KingFrederick", "Prussia", berlin, slackUserId: "PLACEHOLDER");
        var general = new General("GeneralL", "Prussia", berlin);

        _state.Entities.Register(king);
        _state.Entities.Register(general);
    }

    // Called by SlackCommandHandler when a player issues a Slack order.
    // Spawns a messenger traveling from the king to the recipient.
    public string DispatchOrder(string slackUserId, string recipientId, string content)
    {
        var king = _state.Entities.AllOf<King>()
            .FirstOrDefault(k => k.SlackUserId == slackUserId);
        if (king == null) return "No kingdom found for your account.";

        var recipient = _state.Entities.Get(recipientId);
        if (recipient == null) return $"Unknown entity '{recipientId}'.";

        var travelDays = _state.Map.ShortestTravelTime(king.Location, recipient.Location) ?? 1.0;
        var message = new Message(king.Id, recipientId, content, _state.Clock.Now);
        var messenger = new Messenger(
            Guid.NewGuid().ToString(),
            king.FactionId,
            king.Location,
            message,
            recipientId
        );

        _state.Entities.Register(messenger);
        _state.Scheduler.Schedule(
            new MessengerArrivesEvent(recipientId, messenger.Id, message, _state.Clock.After(travelDays)));

        return $"Order dispatched. Messenger reaches {recipientId} in {travelDays:F1} game-days.";
    }

    // Called by GameLoopService on each tick.
    public async Task ProcessDueEventsAsync()
    {
        foreach (var gameEvent in _state.Scheduler.GetDueEvents(_state.Clock.Now))
            await ProcessEventAsync(gameEvent);
    }

    private async Task ProcessEventAsync(GameEvent gameEvent)
    {
        switch (gameEvent)
        {
            case MessengerArrivesEvent arrives:
                await HandleMessengerArrivesAsync(arrives);
                break;

            case EntityArrivesEvent arrives:
                await HandleEntityArrivesAsync(arrives);
                break;
        }
    }

    private async Task HandleMessengerArrivesAsync(MessengerArrivesEvent e)
    {
        var messenger = _state.Entities.Get<Messenger>(e.MessengerId);
        if (messenger == null || !messenger.IsAlive) return;

        var recipient = _state.Entities.Get(e.TargetEntityId);
        if (recipient == null) return;

        messenger.Location = recipient.Location;

        // Fire game-logic triggers on the recipient (e.g. MoveOrderTrigger on a General)
        recipient.HandleEvent(e, _state);

        // Notify the player if the recipient is their king
        if (recipient is King king)
        {
            await _notifier.NotifyAsync(king.SlackUserId,
                $"Message from {e.Message.SenderId}: {e.Message.Content}");
        }
    }

    private async Task HandleEntityArrivesAsync(EntityArrivesEvent e)
    {
        var entity = _state.Entities.Get(e.TargetEntityId);
        var destination = _state.Map.GetRegion(e.DestinationRegionName);
        if (entity == null || destination == null) return;

        entity.Location = destination;
        entity.HandleEvent(e, _state);

        // Notify the king of the same faction
        var king = _state.Entities.AllOf<King>()
            .FirstOrDefault(k => k.FactionId == entity.FactionId);
        if (king != null)
        {
            await _notifier.NotifyAsync(king.SlackUserId,
                $"{entity.Id} has arrived at {destination.Name}.");
        }
    }
}
