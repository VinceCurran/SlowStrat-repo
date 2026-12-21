using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Anthropic;
using Anthropic.Models.Messages;
using Anthropic.Models.Messages.Batches;
using Microsoft.Extensions.Logging;

namespace SlackStrategyGame.GameLogic;

// Collects questions for a few minutes and sends them to Claude as one batch, which costs half as much
// as asking one at a time. Most batches take less than an hour, but they can take up to a day.
public class ClaudeBatches
{
    private record Waiting(string Id, Params Question, DateTime GiveUpAt, TaskCompletionSource<string?> Answer);

    private readonly AnthropicClient _client;
    private readonly ILogger _logger;
    private readonly TimeSpan _collectFor;
    private readonly TimeSpan _checkEvery;
    private List<Waiting> _next = new();

    public ClaudeBatches(AnthropicClient client, ILogger logger, TimeSpan collectFor, TimeSpan checkEvery)
    {
        _client = client;
        _logger = logger;
        _collectFor = collectFor;
        _checkEvery = checkEvery;
    }

    // The text of the answer, or null if there wasn't one by then.
    public async Task<string?> AskAsync(Params question, DateTime giveUpAt)
    {
        var waiting = new Waiting(Guid.NewGuid().ToString("N"), question, giveUpAt, new(TaskCreationOptions.RunContinuationsAsynchronously));
        lock (this)
        {
            _next.Add(waiting);
            if (_next.Count == 1) _ = Task.Run(SendAsync);
        }
        try { return await waiting.Answer.Task.WaitAsync(TimeSpan.FromTicks(Math.Max(0, (giveUpAt - DateTime.UtcNow).Ticks))); }
        catch (TimeoutException) { return null; }
    }

    private async Task SendAsync()
    {
        await Task.Delay(_collectFor);
        List<Waiting> asked;
        lock (this) (asked, _next) = (_next, new());
        try
        {
            var batch = await _client.Messages.Batches.Create(new BatchCreateParams
            {
                Requests = asked.Select(w => new Request { CustomID = w.Id, Params = w.Question }).ToList()
            });
            _logger.LogInformation("Sent {Count} questions to Claude in batch {Id}", asked.Count, batch.ID);
            await CollectAsync(batch.ID, asked);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not send a batch of {Count} questions", asked.Count);
        }
        foreach (var w in asked) w.Answer.TrySetResult(null);
    }

    private async Task CollectAsync(string batchId, List<Waiting> asked)
    {
        var lastWanted = asked.Max(w => w.GiveUpAt);
        while (DateTime.UtcNow < lastWanted)
        {
            await Task.Delay(_checkEvery);
            try
            {
                if ((await _client.Messages.Batches.Retrieve(batchId)).ProcessingStatus != "ended") continue;

                var answered = 0;
                // Results come back in any order.
                await foreach (var item in _client.Messages.Batches.ResultsStreaming(batchId))
                {
                    if (asked.FirstOrDefault(w => w.Id == item.CustomID) is not { } waiting) continue;
                    var text = item.Result.TryPickSucceeded(out var ok) && ok.Message.StopReason == "end_turn"
                        ? ok.Message.Content.Select(b => b.Value).OfType<TextBlock>().LastOrDefault()?.Text
                        : null;
                    if (text != null) answered++;
                    waiting.Answer.TrySetResult(text);
                }
                _logger.LogInformation("Batch {Id} is back with {Answered} of {Count} answers", batchId, answered, asked.Count);
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not check batch {Id}; trying again", batchId);
            }
        }
        // Nobody is waiting any more, so don't pay for the rest.
        await _client.Messages.Batches.Cancel(batchId);
    }
}
