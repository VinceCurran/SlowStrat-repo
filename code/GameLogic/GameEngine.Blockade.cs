using System;
using System.Linq;
using System.Threading.Tasks;

namespace SlackStrategyGame.GameLogic;

// Generals and armies stopping messengers on the road. Unlike a spy's work this is done openly and by
// force: the message never arrives, and the ruler who sent the messenger hears who did it.
public partial class GameEngine
{
    private const string AggressionWarning =
        "\n:crossed_swords: Stopping messengers by force is an act of aggression. Their ruler will hear who did it, and may take it as an act of war.";

    private async Task ObeyBlockadeOrderAsync(Entity unit, Message message)
    {
        if (unit is not (General or Army) || _state.Entities.Get(message.SenderId) is not King king || king.FactionId != unit.FactionId) return;

        // Marching orders replace whatever they were doing.
        if (message.Content.StartsWith(MoveOrderTrigger.Prefix, StringComparison.OrdinalIgnoreCase))
        {
            await SetBlockadeAsync(unit, null);
            return;
        }

        var (order, _) = BlockadeOrder.Read(_state, unit.FactionId, message.Content);
        if (order == null) return;
        if (order.Lift)
        {
            await SetBlockadeAsync(unit, null);
            FieldReport.Send(_state, unit, "We are letting messengers pass again.");
            return;
        }

        var place = order.Place ?? _state.Map.GetRegion(unit.March?.DestinationRegionName ?? "") ?? unit.Location;
        await SetBlockadeAsync(unit, new Blockade(place.Name, order.Against.Select(k => k.FactionId).ToList()));
        if (unit.March == null && unit.Location == place)
        {
            FieldReport.Send(_state, unit, $"We hold the road at {place.Name} and will stop {Whose(unit.Blockade!)} messengers.");
            return;
        }
        var days = March.Begin(_state, unit, place);
        FieldReport.Send(_state, unit, $"I am marching to {place.Name} to stop {Whose(unit.Blockade!)} messengers, arriving in {days:F1} game-days.");
    }

    private string Whose(Blockade b) => b.Against.Count == 0 ? "all rival"
        : string.Join(" and ", b.Against.Select(f => $"{_state.KingOf(f)?.Id ?? f}'s"));

    // True if someone took the message here, which ends the messenger's ride.
    private async Task<bool> StoppedByForceAsync(Messenger messenger, Region here)
    {
        var message = messenger.Payload;
        var target = _state.Addressee(message.RecipientId);
        var units = _state.Entities.All()
            .Where(u => u.Blockade is { } b && u.March == null && u.Location == here && b.RegionName == here.Name
                && u.FactionId != messenger.FactionId && u.FactionId != target?.FactionId
                && (b.Against.Count == 0 || b.Against.Contains(messenger.FactionId))
                && !message.Lineage.Contains(u.FactionId))
            .GroupBy(u => u.FactionId)
            .Select(g => g.OrderByDescending(u => StopChance(u, messenger)).First())
            .ToList();

        foreach (var unit in units)
        {
            if (_state.KingOf(unit.FactionId) is not { } king) continue;
            if (_dice.NextDouble() * 100 >= StopChance(unit, messenger))
            {
                var chase = new MessengerChasedPayload(messenger.Id, $"{unit.Id} of {unit.FactionId} at {here.Name}");
                messenger.ChasedBy = chase.By;
                await LogAsync("MessengerChased", chase);
                continue;
            }

            messenger.Kill();
            messenger.Location = here;
            await LogAsync("MessengerKilled", new MessengerKilledPayload(messenger.Id));

            // Neither account can be stopped again by the same faction, or two blockades could go on for ever.
            string[] lineage = [.. message.Lineage, unit.FactionId];
            var text = message.Content.Length > 800 ? message.Content[..800] + "…" : message.Content;
            if (message.Silver > 0) await SettleSilverAsync(unit.FactionId, message.Silver);
            Courier.Send(_state, unit, king, king.Location,
                $"We stopped a messenger by force at {here.Name}, riding from {NameOfSender(message)} to {message.RecipientId}. They carried this, and it will not arrive:\n\"{text}\"" +
                (message.Silver > 0 ? $"\nThe {message.Silver:0.#} oz of silver they had with them is yours now." : ""),
                (message.Report ?? []).Where(s => s.FactionId != unit.FactionId).Select(s => s with { ReportedBy = unit.Id }).ToList(), lineage);
            if (_state.KingOf(messenger.FactionId) is { } wronged)
                Courier.Send(_state, messenger, wronged, wronged.Location,
                    $"{unit.Id} of {unit.FactionId} stopped me by force at {here.Name} and took the message I carried from {NameOfSender(message)} to {message.RecipientId}. " +
                    "It will not arrive. Many would call this an act of war.", [FieldReport.See(_state, unit, messenger)], lineage);
            return true;
        }
        return false;
    }

    // Percent. A sharp and cunning general sees through a disguise; a sharp messenger slips past.
    private static double StopChance(Entity unit, Messenger messenger) => Math.Clamp(
        (unit is General g ? 45 + (g.Sheet.Intelligence + g.Sheet.Guile) * 3 : 75) - messenger.Sheet.Intelligence * 3, 20, 90);

    private string NameOfSender(Message message) => _state.Entities.Get(message.SenderId) is Messenger m
        ? $"a messenger of {_state.KingOf(m.FactionId)?.Id ?? m.FactionId}" : message.SenderId;

    private async Task SetBlockadeAsync(Entity unit, Blockade? blockade)
    {
        if (unit.Blockade == null && blockade == null) return;
        unit.Blockade = blockade;
        await LogAsync("BlockadeChanged", new BlockadeChangedPayload(unit.Id, blockade));
    }

    private record BlockadeChangedPayload(string UnitId, Blockade? Blockade);
    private record MessengerChasedPayload(string MessengerId, string By);
}
