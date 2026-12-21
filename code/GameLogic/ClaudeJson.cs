using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Anthropic;
using Anthropic.Models.Beta.Messages;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace SlackStrategyGame.GameLogic;

// Asks Claude one question and gets JSON in a fixed shape back, or null if anything goes wrong.
// The game always carries on without an answer.
public class ClaudeJson
{
    private readonly AnthropicClient _client = new() { Timeout = TimeSpan.FromSeconds(60) };
    private readonly ILogger _logger;

    public string Model { get; }

    public ClaudeJson(IConfiguration config, ILogger logger)
    {
        Model = config["AgentModel"] is { Length: > 0 } model ? model : "claude-opus-5-6";
        _logger = logger;
    }

    public async Task<T?> AskAsync<T>(string about, string rules, string schema, string question, Func<string, T> read) where T : class
    {
        try
        {
            var request = new MessageCreateParams
            {
                Model = Model,
                MaxTokens = 4000,
                System = rules,
                OutputConfig = new BetaOutputConfig { Effort = Effort.Low, Format = new BetaJsonOutputFormat { Schema = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(schema)! } },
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
            return read(response.Content.Select(b => b.Value).OfType<BetaTextBlock>().Last().Text);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No answer for {Name}", about);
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
