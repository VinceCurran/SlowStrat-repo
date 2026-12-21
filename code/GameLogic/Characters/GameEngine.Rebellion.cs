using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SlackStrategyGame.GameLogic;

// What happens to a king who doesn't rule: whispers, pledges, an open demand, and in the end an
// armed camp outside the seat. A king can win people back at any point up to the fight.
public partial class GameEngine
{
    private const double Household = 4;     // the king's own guards
    private const double Reconciled = 45;   // favour at which nobody rebels
    private const double CampDays = 2;      // outside the seat, waiting to see if the king gives way
    private const int DemandDays = 4;       // from the demand to the rising

    // How much someone counts for in a rebellion, before their character is weighed.
    private static double Weight(Npc npc) => npc switch { General => 4, Lord => 3, _ => 1 };

    private static double Power(Npc npc) => Weight(npc) * (10 + npc.Sheet.Charisma + npc.Sheet.Intelligence) / 20.0;

    private List<Npc> Court(string factionId) =>
        _state.Entities.AllOf<Npc>().Where(n => n.FactionId == factionId && n is not King && IsLiving(n)).ToList();

    private Npc? RisingAgainst(King king) => Court(king.FactionId).FirstOrDefault(n => n.Mind.Stage == PlotStage.Risen);

    // ── Plotting ─────────────────────────────────────────────────────────────

    private IEnumerable<Option> PlotOptions(Npc npc, King king)
    {
        if (!king.IsPlayer) yield break;
        var m = npc.Mind;
        var court = Court(npc.FactionId);

        if (RisingAgainst(king) is { } rebel)
        {
            if (npc is General or Lord && m.Plot == null && m.Favour >= 40 && npc.Location != king.Location && npc.March == null)
                yield return new Option("defend", $"{rebel.Id} has risen against {king.Id}. Ride to the king's side", 0, async text =>
                {
                    await SetBlockadeAsync(npc, null);
                    await SetOutAsync(npc, king, king.Location, text ?? $"{rebel.Id} has risen against you. I am coming to stand at your side.");
                }, Must: true);
            yield break;
        }

        if (m.Plot == null)
        {
            if (court.Any(n => n.Mind.Plot != null) || court.Count(n => n is Lord or General) == 0) yield break;
            if (m.Favour >= 30 || (m.KingIdle < 5 && m.Favour >= 12)) yield break;
            yield return new Option("plot", $"Decide that {king.Id} must go, and start looking for others who agree", npc.Sheet.Ambition * 4, async _ =>
            {
                await SetMindAsync(npc, m with { Plot = npc.Id, Stage = PlotStage.Sounding, StageDays = 0 });
                await RememberAsync(npc, "I have decided that this king must go. I will find out who agrees.", king.Id);
            }, Must: m.Favour < 10);
            yield break;
        }
        if (m.Plot != npc.Id) yield break;

        if (m.Stage == PlotStage.Sounding)
        {
            var needed = Math.Max(4, court.Sum(Weight) / 2);
            var pledged = Weight(npc) + court.Where(n => m.Pledged?.Contains(n.Id) == true).Sum(Weight);
            if (pledged >= needed)
                yield return new Option("demand", $"Enough have pledged. Tell {king.Id} openly to rule or be replaced", 0, async text =>
                {
                    Courier.Send(_state, npc, king, king.Location, WithFacts(text,
                        "I speak for more people than myself. This kingdom has no king worth the name. Rule us, or we will choose someone who will. You have a few days to show us."), purpose: Purpose.Demand);
                    await SetMindAsync(npc, npc.Mind with { Stage = PlotStage.Demanded, StageDays = 0 });
                }, Must: true);
            else if (court.Where(n => n != npc && m.Sounded?.Contains(n.Id) != true)
                         .OrderByDescending(n => m.Tie(n.Id) + Weight(n)).FirstOrDefault() is { } candidate)
                yield return new Option("sound:" + candidate.Id, $"Write secretly to {candidate.Id}, and ask them to join you against {king.Id}", 0, async text =>
                {
                    Courier.Send(_state, npc, candidate, Whereabouts(npc, candidate), WithFacts(text,
                        "The seat may as well be empty. If the king will not rule, then we should choose someone who will. Are you with me?"), purpose: Purpose.Plot);
                    await SetMindAsync(npc, npc.Mind with { Sounded = [.. m.Sounded ?? [], candidate.Id], StageDays = 0 });
                }, Must: true);
        }

        if (m.Stage == PlotStage.Demanded && m.StageDays >= DemandDays && (m.KingIdle >= 3 || m.Favour < 12))
            yield return new Option("rise", $"{king.Id} has had time enough. March on the seat", 0, text => RiseAsync(npc, king, text), Must: true);
    }

    // Those who have made their peace leave the plot, and those whose leader has given up go home.
    private async Task TakeStockOfPlotAsync(Npc npc, King king)
    {
        var m = npc.Mind;
        if (npc is Agent { IsSpy: true, March: null } spy && m.Plot == null && spy.Location == king.Location) await OverhearPlotAsync(spy, king);
        if (m.Plot == null || m.Stage == PlotStage.Risen) return;

        if (!king.IsPlayer || m.Favour >= Reconciled || (m.Plot != npc.Id && _state.Entities.Get<Npc>(m.Plot)?.Mind.Plot != m.Plot))
        {
            await SetMindAsync(npc, m.WithoutPlot());
            await RememberAsync(npc, "I want no more to do with the plot.");
        }
        // Nobody else to ask, and not enough have pledged: try them all again, now that more time has passed.
        else if (m.Stage == PlotStage.Sounding && m.StageDays >= 5)
            await SetMindAsync(npc, m with { Sounded = m.Pledged, StageDays = 0 });
    }

    private async Task HearOfPlotAsync(Npc npc, Npc sender, Purpose purpose)
    {
        var m = npc.Mind;
        if (purpose != Purpose.Plot)
        {
            if (m.Plot != npc.Id) return;
            await SetMindAsync(npc, purpose == Purpose.Pledge
                ? m.WithTie(sender.Id, 1) with { Pledged = [.. (m.Pledged ?? []).Where(p => p != sender.Id), sender.Id] }
                : m.WithTie(sender.Id, -2));
            return;
        }
        if (m.Plot != null || m.Stage == PlotStage.Risen || _state.KingOf(npc.FactionId) is not { } king) return;

        var tempted = Math.Clamp(20 + (m.Tie(sender.Id) + sender.Sheet.Charisma + npc.Sheet.Ambition - npc.Sheet.Loyalty) * 2, 8, Reconciled);
        if (m.Favour < tempted)
        {
            await SetMindAsync(npc, m with { Plot = sender.Id, Stage = PlotStage.Pledged, StageDays = 0 });
            Courier.Send(_state, npc, sender, Whereabouts(npc, sender), "I am with you. Say when.", purpose: Purpose.Pledge);
            return;
        }
        Courier.Send(_state, npc, sender, Whereabouts(npc, sender), "I will not do it. Think again, before someone hears of this.", purpose: Purpose.Refusal);
        if (m.Favour >= 35 && npc.Sheet.Loyalty >= 6)
            Courier.Send(_state, npc, king, king.Location, $"{sender.Id} has asked me to turn against you. I refused, but others may not. Win them back while you can.", purpose: Purpose.Warning);
    }

    // A spy at the seat keeps an ear out for treason too.
    private async Task OverhearPlotAsync(Agent spy, King king)
    {
        if (_state.Silver.Balance(spy.FactionId) <= 0) return;
        var plotter = Court(spy.FactionId).Where(n => n.Mind.Plot != null && !spy.Record.Any(r => r.About == n.Id && r.Text.StartsWith(Overheard)))
            .OrderByDescending(n => n.Mind.Plot == n.Id).FirstOrDefault();
        if (plotter == null || _dice.NextDouble() * 100 >= spy.Sheet.Intelligence * 3) return;
        await RememberAsync(spy, $"{Overheard} {plotter.Id} is plotting against the king.", plotter.Id);
        Courier.Send(_state, spy, king, king.Location, $"There is talk that {plotter.Id} is plotting against you. I believe it.", purpose: Purpose.Warning);
    }

    private const string Overheard = "I found out that";

    // ── The rising ───────────────────────────────────────────────────────────

    private async Task RiseAsync(Npc leader, King king, string? text)
    {
        var rebels = Court(leader.FactionId).Where(n => n == leader || (n.Mind.Plot == leader.Id && n.Mind.Favour < Reconciled)).ToList();
        var longest = 0.0;
        foreach (var rebel in rebels)
        {
            await SetBlockadeAsync(rebel, null);
            await SetMindAsync(rebel, rebel.Mind with { Plot = leader.Id, Stage = PlotStage.Risen, StageDays = 0, OwnErrand = true });
            await RememberAsync(rebel, $"We have risen against {king.Id}.", king.Id);
            // Filid and spies are only any help if they are already at the seat.
            if (rebel is Lord or General) longest = Math.Max(longest, March.Begin(_state, rebel, king.Location));
        }
        Courier.Send(_state, leader, king, king.Location, WithFacts(text,
            $"You had your chance. We are marching on {king.Location.Name}: {string.Join(", ", rebels.Select(r => r.Id))}. Come to terms with us before we get inside, or lose your throne."), purpose: Purpose.Demand);
        _state.Scheduler.Schedule(new RebellionEvent(leader.Id, _state.Clock.After(longest + CampDays)));
    }

    private async Task HandleRebellionAsync(RebellionEvent e)
    {
        if (_state.Entities.Get<Npc>(e.TargetEntityId) is not { Mind.Stage: PlotStage.Risen } instigator
            || _state.KingOf(instigator.FactionId) is not { } king) return;

        var court = Court(instigator.FactionId);
        var risen = court.Where(n => n.Mind.Stage == PlotStage.Risen).ToList();
        var rebels = risen.Where(n => n.Mind.Favour < Reconciled && n.Location == king.Location).ToList();
        var loyal = court.Except(risen).Where(n => n.Location == king.Location && n.March == null && n.Mind.Favour >= 30).ToList();
        var leader = rebels.Contains(instigator) ? instigator : rebels.OrderByDescending(n => n.Sheet.Ambition).FirstOrDefault();

        var attack = rebels.Sum(Power) * (0.75 + _dice.NextDouble() * 0.5);
        var defence = Household + loyal.Sum(Power);
        var stoodBy = loyal.Count == 0 ? "Nobody but your own guards stood by you." : $"{string.Join(", ", loyal.Select(l => l.Id))} stood by you.";

        if (leader != null && attack > defence) await OverthrowAsync(king, leader, rebels, stoodBy);
        else await PutDownAsync(king, instigator, rebels, risen, stoodBy);
        await PersistChangesAsync();
    }

    private async Task PutDownAsync(King king, Npc instigator, IReadOnlyList<Npc> rebels, IReadOnlyList<Npc> risen, string stoodBy)
    {
        foreach (var rebel in risen.Where(r => r != instigator || rebels.Count == 0))
        {
            // Pardoned, and wary. They will need a reason to try again.
            await SetMindAsync(rebel, rebel.Mind.WithoutPlot() with { Favour = Math.Max(rebel.Mind.Favour, 40), KingIdle = 0, Reminded = false });
            await RememberAsync(rebel, "The rising came to nothing, and I was pardoned.", king.Id);
        }
        if (rebels.Count == 0)
        {
            await NotifyAsync(king, $":dove_of_peace: The rebels outside {king.Location.Name} have laid down their arms. {instigator.Id} and the others go home.");
            return;
        }

        await NotifyAsync(king, $":crossed_swords: The rebels tried to take {king.Location.Name} by force, and failed. {stoodBy} " +
            $"*{instigator.Id}* has fled across the sea and is outlawed." + (risen.Count > 1 ? " The rest have been pardoned." : "") + " You keep your throne, for now.");
        await RemoveNpcAsync(instigator);
        await ReplaceLordAsync(king, instigator);
    }

    private async Task OverthrowAsync(King king, Npc leader, IReadOnlyList<Npc> rebels, string stoodBy)
    {
        var name = leader.Id.Split(' ', 2)[^1];
        var newId = $"King {name}";
        while (_state.Entities.Get(newId) != null || _state.Deposed.ContainsKey(newId)) newId += " Óg";

        if (leader is Agent agent) StopWork(agent);
        var crowning = new KingOverthrownPayload(king.Id, leader.Id, newId, leader.Sheet);
        await SettleSilverAsync(king.FactionId);
        Crown(crowning, _state.Clock.Now);
        await LogAsync("KingOverthrown", crowning);

        var usurper = _state.Entities.Get<King>(newId)!;
        await BeginLifeAsync(usurper, $"I overthrew {king.Id} and took the throne of {king.FactionId}.");
        foreach (var npc in Court(king.FactionId))
        {
            await SetMindAsync(npc, npc.Mind.WithoutPlot() with { Favour = rebels.Contains(npc) ? 75 : 45, KingIdle = 0, DaysUnheard = 0, Reminded = false, PleaDays = null });
            await RememberAsync(npc, $"{king.Id} was overthrown. {newId} rules now.", newId);
        }
        await ReplaceLordAsync(usurper, leader);

        await NotifyAsync(king, $":crown: *You have been overthrown.* {string.Join(", ", rebels.Select(r => r.Id))} broke into {king.Location.Name}. {stoodBy} " +
            $"*{leader.Id}* now rules {king.FactionId} as {newId}, and you have fled with nothing.\nType *join [name]* to try again somewhere else, under a new name.");
        foreach (var other in _state.Entities.AllOf<King>().Where(k => k.IsPlayer).ToList())
            await NotifyAsync(other, $":crown: Word spreads across Ireland: {king.Id} of {king.FactionId} has been overthrown by their own people. {newId} rules there now.");
    }

    // The leader becomes king in place of the old one. Also used when replaying the log.
    private void Crown(KingOverthrownPayload r, DateTime when)
    {
        if (_state.Entities.Get<King>(r.KingId) is not { } old) return;
        var leader = _state.Entities.Get<Npc>(r.LeaderId);
        var usurper = new King(r.NewKingId, old.FactionId, old.Location, King.Usurper, r.Sheet);
        if (leader != null)
        {
            usurper.Record.AddRange(leader.Record);
            usurper.Mind = leader.Mind.WithoutPlot() with { Favour = 100, Trouble = null, PleaDays = null, OwnErrand = false };
            ForgetNpc(leader);
            // Reports still on their way to the rebels reach them on the throne.
            _state.Deposed[r.LeaderId] = r.NewKingId;
        }
        ForgetNpc(old);
        _state.Deposed[r.KingId] = r.NewKingId;
        _state.Entities.Register(usurper);
        RecordFirstPosition(usurper, when);
    }

    // A kinsman takes over the land.
    private async Task ReplaceLordAsync(King king, Npc gone)
    {
        if (gone is Lord lord) await AddLordAsync(king, lord.Holding, notAgain: gone.Id);
    }

    private async Task RemoveNpcAsync(Npc npc)
    {
        if (npc is Agent agent)
        {
            await SettleSilverAsync(agent.FactionId);
            await RemoveAgentAsync(agent);
            return;
        }
        if (npc.March != null) _state.Scheduler.Cancel(npc.March);
        ForgetNpc(npc);
        await LogAsync("NpcGone", new NpcGonePayload(npc.Id));
    }

    private record KingOverthrownPayload(string KingId, string LeaderId, string NewKingId, CharacterSheet Sheet);
}
