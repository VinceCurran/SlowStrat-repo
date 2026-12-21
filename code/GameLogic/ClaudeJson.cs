using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Anthropic;
using Anthropic.Models.Beta.Messages;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Batched = Anthropic.Models.Messages;

namespace SlackStrategyGame.GameLogic;

// Asks Claude one question and gets JSON in a fixed shape back, or null if anything goes wrong.
// The game always carries on without an answer.
public class ClaudeJson
{
    // A question with less time than this isn't worth putting in a batch.
    private static readonly TimeSpan BatchNeeds = TimeSpan.FromHours(1);
    // If the batch isn't back this long before the answer is needed, ask directly instead.
    private static readonly TimeSpan LastCall = TimeSpan.FromMinutes(10);
    private const int MaxTokens = 4000;

    private readonly AnthropicClient _client;
    private readonly ClaudeBatches _batches;
    private readonly ILogger _logger;

    public string Model { get; }

    public ClaudeJson(IConfiguration config, ILogger<ClaudeJson> logger, AnthropicClient? client = null, TimeSpan? collectFor = null, TimeSpan? checkEvery = null)
    {
        Model = config["AgentModel"] is { Length: > 0 } model ? model : "claude-opus-5-6";
        _logger = logger;
        _client = client ?? new AnthropicClient { Timeout = TimeSpan.FromSeconds(60) };
        _batches = new ClaudeBatches(_client, logger, collectFor ?? TimeSpan.FromMinutes(5), checkEvery ?? TimeSpan.FromMinutes(1));
    }

    // With neededBy far enough off, the question goes in a batch with others, at half the price. Otherwise,
    // or if the batch lets us down, it is asked directly, as long as mayAskDirectly allows it.
    public async Task<T?> AskAsync<T>(string about, string rules, string schema, string question, Func<string, T> read,
        DateTime? neededBy = null, Func<bool>? mayAskDirectly = null) where T : class
    {
        var shape = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(schema)!;
        if (neededBy - DateTime.UtcNow >= BatchNeeds)
        {
            // No fallback model here: batches don't take one.
            var text = await _batches.AskAsync(new Batched.Batches.Params
            {
                Model = Model,
                MaxTokens = MaxTokens,
                System = rules,
                OutputConfig = new Batched.OutputConfig { Effort = Batched.Effort.Low, Format = new Batched.JsonOutputFormat { Schema = shape } },
                Messages = [new Batched.UserMessageParam { Content = question }]
            }, neededBy!.Value - LastCall);
            if (text != null && TryRead(about, text, read) is { } answer) return answer;
        }
        if (mayAskDirectly?.Invoke() == false) return null;
        return await AskDirectlyAsync(about, rules, shape, question) is { } reply ? TryRead(about, reply, read) : null;
    }

    private async Task<string?> AskDirectlyAsync(string about, string rules, Dictionary<string, JsonElement> shape, string question)
    {
        try
        {
            var request = new MessageCreateParams
            {
                Model = Model,
                MaxTokens = MaxTokens,
                System = new List<BetaTextBlockParam> { new() { Text = rules, CacheControl = new BetaCacheControlEphemeral() } },
                OutputConfig = new BetaOutputConfig { Effort = Effort.Low, Format = new BetaJsonOutputFormat { Schema = shape } },
                Messages = [new BetaUserMessageParam { Content = question }]
            };
            // If a safety check declines the request, another model answers it. Haiku doesn't offer this.
            if (!Model.Contains("haiku"))
                request = request with { Betas = ["server-side-fallback-2026-07-01"], Fallbacks = new Default() };

            var response = await _client.Beta.Messages.Create(request);
            if (response.StopReason != "end_turn")
            {
                _logger.LogWarning("No answer for {Name}: stopped with {Reason}", about, response.StopReason?.Raw());
                return null;
            }
            return response.Content.Select(b => b.Value).OfType<BetaTextBlock>().Last().Text;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No answer for {Name}", about);
            return null;
        }
    }

    private T? TryRead<T>(string about, string text, Func<string, T> read) where T : class
    {
        try { return read(text); }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Unreadable answer for {Name}", about);
            return null;
        }
    }

    // One line of plain text: no Slack links, mentions or formatting.
    public static string PlainLine(string? text, int max)
    {
        var line = string.Join(" ", new string((text ?? "").Where(c => !"<>&_*`~".Contains(c)).ToArray())
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length > max ? line[..max] : line;
    }
}
