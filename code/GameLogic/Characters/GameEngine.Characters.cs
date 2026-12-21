using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SlackStrategyGame.GameLogic;

// Characters with a will of their own: what they remember, what they need, what they choose to do
// each day, and what they write to each other. Plots and rebellion are in GameEngine.Rebellion.cs.
public partial class GameEngine
{
    private readonly INpcMind? _npcMind;

    // The AI's answers, asked for a day ahead so the game never waits on them.
    private readonly Dictionary<string, Task<NpcCounsel?>> _thoughts = new();

    // Kingdoms that have been given lords, so games saved before lords existed get theirs once.
    private readonly HashSet<string> _hasHadLords = new();

    private const int MaxLords = 3;
    private const int GoodSilver = 5;    // enough to settle a lord's trouble
    private const int PleaPatience = 6;  // days before an unanswered plea is held against the king
    private const int TroubleLasts = 12;

    // ── Coming and going ─────────────────────────────────────────────────────

    // After a restart: everyone picks up where they left off, and games saved before characters had
    // lives of their own are brought up to date.
    private async Task WakeNpcsAsync(IReadOnlyList<GameEvent> restored)
    {
        foreach (var thought in restored.OfType<NpcThinksEvent>())
            if (_state.Entities.Get<Npc>(thought.TargetEntityId) is { } npc) npc.NextThought = thought;

        foreach (var king in _state.Entities.AllOf<King>().Where(k => k.IsPlayer).ToList())
        {
            if (king.LastActed == null) await ActedAsync(king);
            if (!_hasHadLords.Contains(king.FactionId)) await GrantHoldingsAsync(king);
        }
        foreach (var npc in _state.Entities.AllOf<Npc>().Where(IsLiving).ToList())
        {
            if (npc.NextThought == null) ScheduleThought(npc, _dice.NextDouble());
            else AskMind(npc);
        }
    }

    private static bool IsLiving(Npc npc) => npc.HasOwnWill && npc is not Agent { State.Caught: true };

    private async Task BeginLifeAsync(Npc npc, string firstMemory)
    {
        await RememberAsync(npc, firstMemory);
        await SetMindAsync(npc, npc.Mind);
        ScheduleThought(npc, _dice.NextDouble());
    }

    // Lords for the outer tricha cét of a king's own tuath.
    private async Task<IReadOnlyList<Lord>> GrantHoldingsAsync(King king)
    {
        if (king.Location.ParentTuath is not { } tuath || tuath.Name != king.FactionId) return [];
        var holdings = tuath.TrichaCeata.Where(r => r != king.Location).OrderBy(_ => _dice.Next()).Take(MaxLords).ToList();
        var lords = new List<Lord>();
        foreach (var holding in holdings) lords.Add(await AddLordAsync(king, holding));
        return lords;
    }

    private async Task<Lord> AddLordAsync(King king, Region holding, string? notAgain = null)
    {
        var name = Lord.PickName(_state.Entities.All().Where(e => e is not Messenger).Select(e => e.Id).Concat(_state.Deposed.Keys).Append(notAgain ?? ""), _dice);
        var lord = new Lord($"Lord {name}", king.FactionId, holding,
            CharacterSheet.Roll(EntityType.Lord, _state.Map.AllProvinces.ToList(), _dice));
        _state.Entities.Register(lord);
        _hasHadLords.Add(king.FactionId);
        await LogEntityRegisteredAsync(lord);
        await BeginLifeAsync(lord, $"I hold {holding.Name} for {king.Id}.");
        return lord;
    }

    private void ForgetNpc(Npc npc)
    {
        if (npc.NextThought != null) _state.Scheduler.Cancel(npc.NextThought);
        npc.NextThought = null;
        _thoughts.Remove(npc.Id);
        _state.Entities.Remove(npc.Id);
        _state.Intel.Forget(npc.FactionId, npc.Id);
    }

    // The ruler has done something their people will hear of.
    private async Task ActedAsync(King king)
    {
        king.LastActed = _state.Clock.Now;
        await LogAsync("KingActed", new KingActedPayload(king.Id, _state.Clock.Now));
    }

    // ── Player commands ──────────────────────────────────────────────────────

    // Silver goes by messenger like everything else, and can be stolen on the way.
    public async Task<string> GrantAsync(string slackUserId, string recipientName, double amount)
    {
        await _gate.WaitAsync();
        try
        {
            var king = FindKingForUser(slackUserId);
            if (king == null) return NotJoined;
            if (!(amount >= 1 && amount <= 10000)) return "Send at least 1 oz of silver.";

            var recipient = (Entity?)FindUnitOf(king, recipientName) ?? FindKing(recipientName);
            if (recipient is not Npc || recipient == king) return $"Nobody called '{recipientName}' serves you, and no ruler goes by that name.";
            var silver = _state.Silver.Balance(king.FactionId);
            if (silver < amount) return $"You have {silver:0.#} oz of silver. See *show silver*.";

            await SettleSilverAsync(king.FactionId, -amount);
            var place = recipient is King ? recipient.Location : LastKnownRegion(king, recipient);
            var days = await SendMessengerAsync(king, recipient, place, $"I send you {amount:0.#} oz of silver.", Purpose.Letter, amount);
            return $"A messenger sets out with {amount:0.#} oz of silver for {recipient.Id}, and should arrive in {days:F1} game-days.";
        }
        finally { _gate.Release(); }
    }

    // ── What they remember ───────────────────────────────────────────────────

    private async Task RememberAsync(Npc npc, string text, string? about = null)
    {
        var memory = new Memory(_state.Clock.Now, text, about);
        npc.Record.Add(memory);
        await LogAsync("NpcRemembers", new NpcRemembersPayload(npc.Id, memory));
    }

    private async Task SetMindAsync(Npc npc, NpcState state)
    {
        npc.Mind = state;
        await LogAsync("NpcChanged", new NpcChangedPayload(npc.Id, state));
    }

    private static string Excerpt(string text)
    {
        text = text.Replace("\n", " ");
        return text.Length > 300 ? text[..300] + "…" : text;
    }

    // ── Hearing from others ──────────────────────────────────────────────────

    private async Task HearAsync(Npc npc, Message message)
    {
        await RememberAsync(npc, $"{NameOfSender(message)} wrote to me{(message.Silver > 0 ? $", with {message.Silver:0.#} oz of silver" : "")}: \"{Excerpt(message.Content)}\"", message.SenderId);
        if (!npc.HasOwnWill) return;

        switch (_state.Entities.Get(message.SenderId))
        {
            case King king when king.FactionId == npc.FactionId:
                await HearFromRulerAsync(npc, message);
                if (message.Purpose == Purpose.Letter && king.IsPlayer) PlanReply(npc, king, message.Content);
                break;
            case King king:
                if (message.Purpose == Purpose.Letter && king.IsPlayer) PlanReply(npc, king, message.Content);
                break;
            case Npc other:
                await HearFromAsync(npc, other, message);
                break;
        }
    }

    // Any word from the ruler ends the silence. A letter means more than an order, an answered plea
    // more still, and silver most of all.
    private async Task HearFromRulerAsync(Npc npc, Message message)
    {
        var m = npc.Mind;
        var letter = message.Purpose == Purpose.Letter;
        var gain = (m.DaysUnheard < 1 ? 0 : letter ? 6 : 3) + (m.PleaDays != null ? 8 : 0) + Math.Min(25, message.Silver * 3);
        var settled = m.Trouble is { } t && t.Kind switch
        {
            TroubleKind.Harvest or TroubleKind.Raiders => message.Silver >= GoodSilver,
            TroubleKind.Feud or TroubleKind.Threat => letter,
            _ => false
        };
        // An order replaces whatever they were doing by their own choice.
        var ordered = message.Purpose == Purpose.None && !message.Content.TrimStart().StartsWith(ReportOrderTrigger.Order, StringComparison.OrdinalIgnoreCase);
        await SetMindAsync(npc, m.WithFavour(gain) with
        {
            DaysUnheard = 0, KingIdle = 0, Reminded = false, PleaDays = null,
            Trouble = settled ? null : m.Trouble,
            OwnErrand = m.OwnErrand && !ordered,
            CalledTo = ordered ? null : m.CalledTo
        });
        if (settled) await RememberAsync(npc, "The king's answer settled my trouble.", message.SenderId);
    }

    private async Task HearFromAsync(Npc npc, Npc sender, Message message)
    {
        switch (message.Purpose)
        {
            case Purpose.Friendly:
                await SetMindAsync(npc, npc.Mind.WithTie(sender.Id, 1).WithFavour(sender.FactionId == npc.FactionId ? 1 : 0));
                break;
            case Purpose.Grumble:
                // Discontent spreads, faster from a charming mouth.
                await SetMindAsync(npc, npc.Mind.WithTie(sender.Id, 1).WithFavour(sender.FactionId == npc.FactionId ? -sender.Sheet.Charisma / 3.0 : 0));
                break;
            case Purpose.Tipoff:
                await SetMindAsync(npc, npc.Mind.WithTie(sender.Id, 1).WithFavour(-3));
                break;
            case Purpose.Thanks:
                await SetMindAsync(npc, npc.Mind.WithTie(sender.Id, 2));
                break;
            case Purpose.Plea when npc is King:
                await AidSubjectAsync((King)npc, sender);
                break;
            case Purpose.Plea when npc is General:
                await SetMindAsync(npc, npc.Mind with { CalledTo = sender.Id });
                break;
            case Purpose.Plot or Purpose.Pledge or Purpose.Refusal when sender.FactionId == npc.FactionId:
                await HearOfPlotAsync(npc, sender, message.Purpose);
                break;
        }
    }

    // A king with no player behind them answers their own people at once.
    private async Task AidSubjectAsync(King king, Npc subject)
    {
        var silver = subject.Mind.Trouble?.Kind is TroubleKind.Raiders or TroubleKind.Harvest
            && _state.Silver.Balance(king.FactionId) >= GoodSilver * 2 ? GoodSilver : 0;
        if (silver > 0) await SettleSilverAsync(king.FactionId, -silver);
        Courier.Send(_state, king, subject, Whereabouts(king, subject),
            silver > 0 ? "Take this silver and settle the matter." : "I have heard you. Hold firm, and do as you judge best.", purpose: Purpose.Letter, silver: silver);
    }

    // They think it over for an hour or so before writing back.
    private void PlanReply(Npc npc, King to, string letter)
    {
        var reply = new NpcRepliesEvent(npc.Id, to.Id, _state.Clock.After(0.05));
        _state.Scheduler.Schedule(reply);
        if (_npcMind != null) _thoughts[reply.Id] = Ask(Brief(npc, [], letter), reply.ScheduledTime);
    }

    private async Task HandleNpcRepliesAsync(NpcRepliesEvent e)
    {
        _thoughts.Remove(e.Id, out var asked);
        if (_state.Entities.Get<Npc>(e.TargetEntityId) is not { } npc || !IsLiving(npc) || _state.Entities.Get<King>(e.ToId) is not { } king) return;
        var counsel = Answer(asked);
        if (counsel != null && king.FactionId == npc.FactionId) await SetMindAsync(npc, npc.Mind.WithFavour(counsel.Feeling));

        var text = !string.IsNullOrWhiteSpace(counsel?.Letter) ? counsel.Letter
            : king.FactionId != npc.FactionId ? $"I have your letter. {(npc is King ? "I will weigh what you say, and remember that you wrote." : $"I serve {_state.KingOf(npc.FactionId)?.Id ?? npc.FactionId}, but I thank you for your words.")}"
            : npc.Mind.Stage == PlotStage.Risen ? "Your words come late. Still, I have read them."
            : (npc.Mind.Favour >= 60 ? "Your words are welcome here. You can count on me."
                : npc.Mind.Favour >= 35 ? "I have your letter, and I am at your service."
                : "So the king remembers us. We will see for how long.")
              + (npc.Mind.Trouble is { } trouble ? $" But my trouble is not over. {Describe(trouble, npc)}" : "");
        Courier.Send(_state, npc, king, king.Location, text, purpose: Purpose.Reply);
        await PersistChangesAsync();
    }

    // ── Arriving somewhere ───────────────────────────────────────────────────

    private async Task ReachedAsync(Npc npc)
    {
        await RememberAsync(npc, $"I came to {npc.Location.Name}.");
        if (npc is Agent agent)
        {
            // Home without being told to come: the king sees them walk in, and stops the extra pay.
            if (!agent.Mind.OwnErrand || agent.State.PostedTo != null || _state.KingOf(agent.FactionId)?.Location != agent.Location) return;
            await SettleSilverAsync(agent.FactionId);
            await SetStateAsync(agent, agent.State with { PayPerDay = Agent.Pay(agent.Type, Stance.Home), OrderedTo = null, OrderedPlace = null, OrderedStance = Stance.Home });
            await SetMindAsync(agent, agent.Mind with { OwnErrand = false });
            return;
        }
        if (npc is not General general || general.Mind.Stage == PlotStage.Risen) return;

        foreach (var lord in _state.Entities.AllOf<Lord>().Where(l => l.FactionId == general.FactionId && l.Location == general.Location && l.Mind.Trouble is { NeedsSpears: true }).ToList())
        {
            // If the king sent the general, the king gets the credit.
            var sent = !general.Mind.OwnErrand;
            var trouble = lord.Mind.Trouble!;
            await RememberAsync(lord, $"{general.Id} came to my aid{(sent ? " on the king's orders" : ", though the king sent no one")}.", general.Id);
            await RememberAsync(general, $"I came to the aid of {lord.Id}.", lord.Id);
            await SetMindAsync(lord, lord.Mind.WithTie(general.Id, 3).WithFavour(sent ? 12 : 2) with { Trouble = null, PleaDays = null });
            Courier.Send(_state, lord, general, general.Location, "You came when I needed you. I won't forget it.", purpose: Purpose.Thanks);
            if (_state.KingOf(lord.FactionId) is { IsPlayer: true } king)
                Courier.Send(_state, lord, king, king.Location, $"{general.Id} has come, and " +
                    (trouble.Kind == TroubleKind.Raiders ? "the raiders are gone." : $"I no longer fear {trouble.By}.") + (sent ? " My thanks to you for sending help." : ""), purpose: Purpose.Reply);
        }
        if (general.Mind.CalledTo is { } caller && _state.Entities.Get<Lord>(caller)?.Mind.Trouble == null)
            await SetMindAsync(general, general.Mind with { CalledTo = null });
    }

    // ── A day in the life ────────────────────────────────────────────────────

    private void ScheduleThought(Npc npc, double days)
    {
        npc.NextThought = new NpcThinksEvent(npc.Id, _state.Clock.After(days));
        _state.Scheduler.Schedule(npc.NextThought);
        AskMind(npc);
    }

    private async Task HandleNpcThinksAsync(NpcThinksEvent e)
    {
        if (_state.Entities.Get<Npc>(e.TargetEntityId) is not { } npc || npc.NextThought?.Id != e.Id) return;
        npc.NextThought = null;
        _thoughts.Remove(npc.Id, out var asked);
        if (!IsLiving(npc) || _state.KingOf(npc.FactionId) is not { } king) return;

        // The bot was switched off for a while. No player could have ruled in that time, so it
        // doesn't count: carry on from now.
        var late = _state.Clock.RealNow - e.ScheduledTime;
        if (late > _state.Clock.ToRealTime(1) && late > TimeSpan.FromMinutes(5))
        {
            _state.Clock.EnterEvent(_state.Clock.RealNow);
            ScheduleThought(npc, _dice.NextDouble());
            await PersistChangesAsync();
            return;
        }

        var counsel = Answer(asked);
        await TakeStockAsync(npc, king, counsel);
        var options = Options(npc, king);
        var choice = options.FirstOrDefault(o => o.Must)
            ?? options.FirstOrDefault(o => o.Id == counsel?.Choice)
            ?? Roll(options);
        await choice.Do(choice.Id == counsel?.Choice && !string.IsNullOrWhiteSpace(counsel.Letter) ? counsel.Letter : null);

        if (_state.Entities.Get(npc.Id) == npc) ScheduleThought(npc, 1);
        await PersistChangesAsync();
    }

    private Option Roll(IReadOnlyList<Option> options)
    {
        var roll = _dice.NextDouble() * options.Sum(o => o.Weight);
        foreach (var option in options)
            if ((roll -= option.Weight) < 0) return option;
        return options[^1];
    }

    // Counts the day against or in favour of the king, and sees what has gone wrong or been put right.
    private async Task TakeStockAsync(Npc npc, King king, NpcCounsel? counsel)
    {
        var before = npc.Mind;
        var ruling = !king.IsPlayer || before.LastThought == null || king.LastActed > before.LastThought;
        var m = before with
        {
            LastThought = _state.Clock.Now,
            KingIdle = ruling ? 0 : before.KingIdle + 1,
            DaysUnheard = king.IsPlayer ? before.DaysUnheard + 1 : 0,
            StageDays = before.StageDays + 1
        };

        var patience = Patience(npc);
        if (m.KingIdle > patience) m = m.WithFavour(-(1.5 + npc.Sheet.Ambition * 0.25));
        // A king who is busy with others is forgiven more easily.
        else if (m.DaysUnheard > patience * 2) m = m.WithFavour(m.Favour > 40 ? -1 : 0);
        else if (m.Favour < 45 + npc.Sheet.Loyalty * 3) m = m.WithFavour(1);
        if (npc is Agent { State.Unpaid: true }) m = m.WithFavour(-3);
        if (counsel != null) m = m.WithFavour(counsel.Feeling);

        var ignored = m.PleaDays >= PleaPatience;
        if (ignored) m = m.WithFavour(-8) with { PleaDays = null };
        else if (m.PleaDays != null) m = m with { PleaDays = m.PleaDays + 1 };

        string? news = null;
        if (m.Trouble is { } trouble)
        {
            trouble = trouble with { Days = trouble.Days + 1 };
            var over = trouble.Kind switch
            {
                TroubleKind.Threat => trouble.By == null || _state.Entities.Get(trouble.By)?.Location != npc.Location,
                TroubleKind.Hunted => npc is not Agent { State: { PostedTo: not null, Suspicion: >= 5 } },
                _ => false
            };
            if (over) (m, news) = (m with { Trouble = null, PleaDays = null }, "My trouble has passed.");
            else if (trouble.Days >= TroubleLasts && trouble.Kind is TroubleKind.Raiders or TroubleKind.Harvest or TroubleKind.Feud)
                (m, news) = (m.WithFavour(-6) with { Trouble = null, PleaDays = null }, "My trouble burned itself out. Nobody helped, and I am the poorer for it.");
            else m = m with { Trouble = trouble };
        }
        else if (FindTrouble(npc) is { } found)
        {
            m = m with { Trouble = found, Feared = found.Kind == TroubleKind.Threat ? found.By : m.Feared };
            news = Describe(found, npc);
        }
        // Someone they feared has gone, so if they come back it is news again.
        if (m.Feared != null && m.Trouble == null && _state.Entities.Get(m.Feared)?.Location != npc.Location) m = m with { Feared = null };

        // The lord who called for help has managed without.
        if (m.CalledTo is { } caller && _state.Entities.Get<Lord>(caller)?.Mind.Trouble is not { NeedsSpears: true }) m = m with { CalledTo = null };

        await SetMindAsync(npc, m);
        if (ignored) await RememberAsync(npc, "The king never answered my plea.", king.Id);
        if (news != null) await RememberAsync(npc, news);
        await TakeStockOfPlotAsync(npc, king);
    }

    // Days without a word before it starts to rankle.
    private static double Patience(Npc npc) => 3 + npc.Sheet.Loyalty * 0.5;

    private Trouble? FindTrouble(Npc npc)
    {
        if (npc.Mind.Stage == PlotStage.Risen) return null;
        if (npc is Agent { State: { PostedTo: not null, Suspicion: >= 5 } }) return new Trouble(TroubleKind.Hunted);
        if (npc is not (Lord or General)) return null;

        if (npc.March == null && npc.Location.OwnedByFactionId == npc.FactionId && _state.Entities.All().FirstOrDefault(e => e is General or Army && e.FactionId != npc.FactionId
                && e.Location == npc.Location && e.March == null && e.Id != npc.Mind.Feared) is { } rival)
            return new Trouble(TroubleKind.Threat, By: rival.Id);

        if (npc is not Lord lord || lord.Location != lord.Holding || _dice.NextDouble() >= 0.03) return null;
        return new Trouble((TroubleKind)_dice.Next(3)); // raiders, harvest or feud
    }

    private string Describe(Trouble trouble, Npc npc) => trouble.Kind switch
    {
        TroubleKind.Raiders => $"Raiders are driving off cattle at {npc.Location.Name}. A general would frighten them away, or {GoodSilver} oz of silver would hire enough spears.",
        TroubleKind.Harvest => $"The harvest has failed at {npc.Location.Name}, and people are going hungry. {GoodSilver} oz of silver would buy grain.",
        TroubleKind.Feud => "Two families here are at each other's throats, and neither will listen to me. A word of judgment from the king would settle it.",
        TroubleKind.Threat => $"{trouble.By} stands at {npc.Location.Name} with armed followers, and I don't know what they want.",
        _ => "Someone here is looking for me. I need to know whether to stay or come home."
    };

    // ── What they could do today ─────────────────────────────────────────────

    // Do is given a letter in the character's own words, or null to use the game's. Must means the
    // situation leaves them no choice.
    private sealed record Option(string Id, string Description, double Weight, Func<string?, Task> Do, bool Must = false);

    private List<Option> Options(Npc npc, King king)
    {
        var options = new List<Option>();
        if (npc.Mind.Stage != PlotStage.Risen)
        {
            options.AddRange(PlotOptions(npc, king));
            options.AddRange(HelpOptions(npc, king));
            options.AddRange(ErrandOptions(npc, king));
            options.AddRange(LetterOptions(npc, king));
        }
        // Last, so that it is what's left when nothing else comes up.
        options.Add(new Option("nothing", "Get on with the day's work", 40, _ => Task.CompletedTask));
        return options;
    }

    private IEnumerable<Option> HelpOptions(Npc npc, King king)
    {
        if (npc.Mind.Trouble is not { } trouble) yield break;

        if (!trouble.HasAsked(king.Id))
            yield return new Option("ask-king", $"Ask {king.Id} for help. {Describe(trouble, npc)}", 0, async text =>
            {
                Courier.Send(_state, npc, king, king.Location, WithFacts(text, Describe(trouble, npc)), purpose: Purpose.Plea);
                await SetMindAsync(npc, npc.Mind with { Trouble = trouble.WithAsked(king.Id), PleaDays = king.IsPlayer ? 0 : null });
            }, Must: true);

        if (npc is Lord && trouble.NeedsSpears && _state.Entities.AllOf<General>().FirstOrDefault(g => g.FactionId == npc.FactionId) is { } general
            && !trouble.HasAsked(general.Id) && general.Location != npc.Location)
            yield return new Option("ask-general", $"Ask {general.Id} to come and help, without waiting for the king", 20 + npc.Sheet.Initiative * 5, async text =>
            {
                Courier.Send(_state, npc, general, Whereabouts(npc, general), WithFacts(text, $"{Describe(trouble, npc)} Will you come?"), purpose: Purpose.Plea);
                await SetMindAsync(npc, npc.Mind with { Trouble = trouble.WithAsked(general.Id) });
            });

        if (npc is Agent agent && trouble is { Kind: TroubleKind.Hunted, Days: >= 5 } && npc.Mind.PleaDays != null && agent.March == null)
            yield return new Option("flee", "No answer has come. Slip away and go home", 0, async text =>
            {
                StopWork(agent);
                await SetStateAsync(agent, agent.State with { PostedTo = null, PostedPlace = null, Stance = Stance.Home, Suspicion = 0 });
                await SetMindAsync(agent, agent.Mind with { OwnErrand = true, Trouble = null, PleaDays = null });
                March.Begin(_state, agent, king.Location);
                Courier.Send(_state, agent, king, king.Location, text ?? "I asked for word and none came. They are close to finding me, so I am coming home.", purpose: Purpose.Reply);
            }, Must: true);
    }

    // The AI writes the letter, but the king must still learn what is wrong and what would help.
    private static string WithFacts(string? text, string facts) => text == null ? facts : $"{text}\n{facts}";

    // How long they wait for orders before acting on their own.
    // Someone the king has posted away from home stays put unless the king seems to have stopped ruling.
    private static bool LeftAlone(Npc npc, King king) =>
        npc.Mind.DaysUnheard >= Math.Max(2, 10 - npc.Sheet.Initiative)
        && (npc.Mind.OwnErrand || npc.Location == HomeOf(npc, king) || npc.Mind.KingIdle > Patience(npc));

    private IEnumerable<Option> ErrandOptions(Npc npc, King king)
    {
        if (npc.March != null || npc.Blockade != null) yield break;

        if (npc is General or Lord && HomeOf(npc, king) is var home && npc.Location != home)
        {
            var defending = npc.Location == king.Location && RisingAgainst(king) != null;
            if ((npc.Mind.OwnErrand || LeftAlone(npc, king)) && !defending)
                yield return new Option("go-home", $"Go home to {home.Name}", 30, text => SetOutAsync(npc, king, home,
                    text ?? $"There is nothing more for me here at {npc.Location.Name}."));
        }

        if (npc is General)
        {
            if (npc.Mind.CalledTo is { } caller && _state.Entities.Get<Lord>(caller) is { } friend && friend.Location != npc.Location
                && (LeftAlone(npc, king) || npc.Location == king.Location))
                yield return new Option("aid:" + friend.Id, $"Go to the aid of {friend.Id} at {friend.Location.Name}",
                    Math.Max(5, 15 + npc.Sheet.Initiative * 5 + npc.Mind.Tie(friend.Id) * 5),
                    text => SetOutAsync(npc, king, friend.Location, text ?? $"{friend.Id} has asked for my help, and I won't wait for leave to give it."));

            if (LeftAlone(npc, king) && !npc.Mind.OwnErrand)
            {
                var land = _state.Map.AllRegions.Where(r => r.OwnedByFactionId == npc.FactionId && r != npc.Location).ToList();
                if (land.Count > 0)
                {
                    var place = land[_dice.Next(land.Count)];
                    yield return new Option("patrol", "Ride out to see that the kingdom's land is safe", npc.Sheet.Initiative * 1.5, text => SetOutAsync(npc, king, place,
                        text ?? "I have had no orders, so I will see for myself that your land is safe."));
                }
            }
        }

        if (npc is Agent { IsSpy: false, State: { PostedTo: null, PostedPlace: null, Expelled: false } } fili && LeftAlone(npc, king) && fili.Location == king.Location
            && _state.Silver.Balance(fili.FactionId) > 10)
        {
            var host = _state.Entities.AllOf<King>().Where(k => k != king && k.SlackUserId != NoPlayer && fili.State.BarredFrom?.Contains(k.FactionId) != true)
                .Select(k => (King: k, Days: _state.Map.ShortestTravelTime(fili.Location, k.Location))).Where(x => x.Days != null)
                .OrderBy(x => x.Days).FirstOrDefault().King;
            if (host != null)
                yield return new Option("visit:" + host.Id, $"Visit the court of {host.Id}, as a courteous guest", npc.Sheet.Initiative * 1.5, async text =>
                {
                    await SetStateAsync(fili, fili.State with { PostedTo = host.FactionId, PostedPlace = null, Stance = Stance.Courtly, Suspicion = 0, Instructions = "" });
                    await SetOutAsync(fili, king, host.Location, text ?? $"A poet who sits at home forgets the craft. I am going to pay my respects to {host.Id}.");
                });
        }
    }

    private static Region HomeOf(Npc npc, King king) => npc is Lord lord ? lord.Holding : king.Location;

    private async Task SetOutAsync(Npc npc, King king, Region place, string why)
    {
        var days = March.Begin(_state, npc, place);
        await RememberAsync(npc, $"I set out for {place.Name} by my own choice. {why}");
        await SetMindAsync(npc, npc.Mind with { OwnErrand = true });
        if (king.IsPlayer) FieldReport.Send(_state, npc, $"{why} I am on my way to {place.Name}, arriving in {days:F1} game-days.");
        await WitnessAsync(npc, "has set out from");
    }

    private IEnumerable<Option> LetterOptions(Npc npc, King king)
    {
        if (king.IsPlayer && !npc.Mind.Reminded && npc.Mind.Plot == null && npc.Mind.KingIdle > Patience(npc))
            yield return new Option("remind", $"Write to {king.Id} to ask why there has been no word", 60, async text =>
            {
                Courier.Send(_state, npc, king, king.Location, text ?? Pick(
                    $"It has been {npc.Mind.DaysUnheard} days since we heard from you. Are you well? People are starting to ask.",
                    "No orders, no letters, no judgments. A kingdom needs its king. Send us word.",
                    "They say at the hearths that the king has lost interest in ruling. Tell me it isn't so."), purpose: Purpose.Reply);
                await SetMindAsync(npc, npc.Mind with { Reminded = true });
            });

        // Friends at home, and whoever they have met at the court or settlement where they are staying.
        var friends = _state.Entities.AllOf<Npc>()
            .Where(o => o != npc && IsLiving(o) && o is not King && (o.FactionId == npc.FactionId || (npc is Agent { IsSpy: false } && o is Agent { IsSpy: false } && o.Location == npc.Location)))
            .OrderByDescending(o => npc.Mind.Tie(o.Id)).ThenBy(_ => _dice.Next()).Take(2);
        var unhappy = npc.Mind.Favour < 35;
        foreach (var friend in friends)
            yield return new Option("write:" + friend.Id, $"Write to {friend.Id}{(friend.FactionId == npc.FactionId ? "" : $" of {friend.FactionId}")}, {(unhappy ? "and complain about the king" : "as a friend")}",
                Math.Max(1, npc.Sheet.Charisma / 2.0 + npc.Mind.Tie(friend.Id) / 2.0), async text =>
                {
                    Courier.Send(_state, npc, friend, Whereabouts(npc, friend), text ?? (unhappy
                        ? Pick("I might as well write to the crows as to the king. Is it the same with you?",
                               "Every kingdom I hear of has a king who rules. Ours has a chair.",
                               "How long are we supposed to manage on our own?")
                        : Pick("How are things with you? All is quiet here. Come and share a cup when you can.",
                               "I was thinking of you at the feast last night. Send me your news.",
                               "If you ever need anything, you have only to ask.")), purpose: unhappy ? Purpose.Grumble : Purpose.Friendly);
                    await SetMindAsync(npc, npc.Mind.WithTie(friend.Id, 1));
                });
    }

    private string Pick(params string[] lines) => lines[_dice.Next(lines.Length)];

    // Where a character would send a messenger to find someone. If they are wrong, the messenger asks around.
    private Region Whereabouts(Npc from, Entity to) =>
        to.Location == from.Location || to is King ? to.Location
        : to is Lord lord ? lord.Holding
        : _state.KingOf(to.FactionId)?.Location ?? to.Location;

    // ── The AI ───────────────────────────────────────────────────────────────

    private void AskMind(Npc npc)
    {
        _thoughts.Remove(npc.Id);
        if (_npcMind == null || !IsLiving(npc) || _state.KingOf(npc.FactionId) is not { } king) return;
        var options = Options(npc, king);
        var brief = Brief(npc, (options.Any(o => o.Must) ? options.Where(o => o.Must).Take(1) : options).Select(o => new NpcOption(o.Id, o.Description)).ToList(), null);
        _thoughts[npc.Id] = Ask(brief, npc.NextThought!.ScheduledTime);
    }

    private Task<NpcCounsel?> Ask(NpcBrief brief, DateTime neededBy) => Task.Run(() => _npcMind!.DecideAsync(brief, neededBy));

    private static NpcCounsel? Answer(Task<NpcCounsel?>? asked) => asked is { IsCompletedSuccessfully: true } ? asked.Result : null;

    private NpcBrief Brief(Npc npc, IReadOnlyList<NpcOption> options, string? answering)
    {
        var m = npc.Mind;
        var king = _state.KingOf(npc.FactionId);
        var role = npc switch
        {
            King => $"ruler of {npc.FactionId}, who took the throne by rebellion",
            Lord l => $"lord of {l.Holding.Name}, serving {king?.Id} of {npc.FactionId}",
            Agent a => $"{(a.IsSpy ? "spy" : "fili (poet and envoy)")} serving {king?.Id} of {npc.FactionId}",
            _ => $"general serving {king?.Id} of {npc.FactionId}"
        };
        var situation = new List<string> { $"At {npc.Location.Name}{(npc.March is { } leg ? $", on the road to {leg.FinalDestinationName ?? leg.DestinationRegionName}" : "")}." };
        if (npc is not King)
        {
            situation.Add($"Goodwill towards the king: {m.Favour:0} out of 100.");
            if (m.DaysUnheard > 1) situation.Add($"Days since the king last wrote: {m.DaysUnheard}.");
            if (m.KingIdle > 1) situation.Add($"Days since anyone heard of the king doing anything at all: {m.KingIdle}.");
        }
        if (m.Trouble is { } t) situation.Add($"Trouble for {t.Days} days: {Describe(t, npc)}");
        if (m.Plot != null) situation.Add(m.Plot == npc.Id ? "Leads a secret plot against the king." : $"Has secretly promised to follow {m.Plot} against the king.");
        if (m.Ties?.Where(x => x.Value != 0).OrderByDescending(x => x.Value).Select(x => $"{x.Key} {x.Value:+0;-0}").ToList() is { Count: > 0 } ties)
            situation.Add($"Friendships, from -10 to 10: {string.Join(", ", ties)}.");

        var record = npc.Record.TakeLast(30).Select(r => $"{_state.Clock.DaysBetween(r.When, _state.Clock.Now):0} days ago: {r.Text}").ToList();
        return new NpcBrief(npc.Id, role, npc.Sheet, situation, record, options, answering);
    }

    private record NpcChangedPayload(string Id, NpcState State);
    private record NpcRemembersPayload(string Id, Memory Memory);
    private record NpcGonePayload(string Id);
    private record KingActedPayload(string Id, DateTime When);
}
