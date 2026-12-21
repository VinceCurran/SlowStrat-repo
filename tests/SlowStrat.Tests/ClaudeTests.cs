using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Anthropic;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SlackStrategyGame.GameLogic;
using Xunit;

namespace SlowStrat.Tests;

// The real SDK talking to a stand-in for the Claude API on this machine.
public class ClaudeTests : IDisposable
{
    private readonly FakeApi _api = new();
    private static readonly TimeSpan Blink = TimeSpan.FromMilliseconds(100);

    private ClaudeJson Claude() => new(new ConfigurationBuilder().Build(), NullLogger<ClaudeJson>.Instance,
        new AnthropicClient { BaseUrl = _api.Url, ApiKey = "test", MaxRetries = 0 }, Blink, Blink);

    private static ClaudeNpcMind Mind(ClaudeJson claude, int perHour = 60) => new(claude, new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["NpcThoughtsPerHour"] = $"{perHour}" }).Build(), NullLogger<ClaudeNpcMind>.Instance);

    private static NpcBrief Brief(string name) => new(name, "lord", CharacterSheet.FromId(name, EntityType.Lord), [], [], [new("nothing", "Nothing")]);
    private static DateTime Tomorrow => DateTime.UtcNow.AddDays(1);

    public void Dispose() => _api.Dispose();

    [Fact]
    public async Task Decisions_with_time_to_spare_share_a_batch()
    {
        var mind = Mind(Claude(), perHour: 0);
        var answers = await Task.WhenAll(Enumerable.Range(0, 30).Select(i => mind.DecideAsync(Brief($"Lord {i}"), Tomorrow)));

        // Results come back in reverse order, and each still reaches whoever asked.
        Assert.Equal(Enumerable.Range(0, 30).Select(i => $"I am Lord {i}"), answers.Select(a => a!.Letter));
        Assert.Equal(1, _api.Batches);
        Assert.Equal(0, _api.Direct);

        Assert.Equal("I am Lord X", (await mind.DecideAsync(Brief("Lord X"), Tomorrow))!.Letter);
        Assert.Equal(2, _api.Batches);
    }

    [Fact]
    public async Task Decisions_needed_soon_are_asked_directly_within_the_limit()
    {
        var mind = Mind(Claude(), perHour: 1);
        Assert.Equal("I am Lord A", (await mind.DecideAsync(Brief("Lord A"), DateTime.UtcNow.AddMinutes(20)))!.Letter);
        Assert.Null(await mind.DecideAsync(Brief("Lord B"), DateTime.UtcNow.AddMinutes(20)));
        Assert.Equal((0, 1), (_api.Batches, _api.Direct));
    }

    [Theory]
    [InlineData("errored"), InlineData("expired"), InlineData("refusal"), InlineData("garbled"), InlineData("rejected")]
    public async Task What_a_batch_cannot_answer_is_asked_directly(string trouble)
    {
        _api.Trouble = trouble;
        Assert.Equal("I am Lord A", (await Mind(Claude()).DecideAsync(Brief("Lord A"), Tomorrow))!.Letter);
        Assert.Equal(1, _api.Direct);
    }

    [Fact]
    public async Task A_late_batch_is_given_up_on_and_cancelled()
    {
        _api.Trouble = "slow";
        var batches = new ClaudeBatches(new AnthropicClient { BaseUrl = _api.Url, ApiKey = "test" }, NullLogger.Instance, Blink, Blink);
        Assert.Null(await batches.AskAsync(new() { Model = "claude-opus-5-6", MaxTokens = 10, Messages = [] }, DateTime.UtcNow.AddSeconds(1)));
        for (var i = 0; i < 50 && !_api.Cancelled; i++) await Task.Delay(100);
        Assert.True(_api.Cancelled);
    }

    [Fact]
    public async Task A_batch_check_that_fails_is_tried_again()
    {
        _api.Trouble = "flaky";
        Assert.Equal("I am Lord A", (await Mind(Claude()).DecideAsync(Brief("Lord A"), Tomorrow))!.Letter);
        Assert.Equal(0, _api.Direct);
    }

    private sealed class FakeApi : IDisposable
    {
        private readonly HttpListener _http = new();
        private readonly Dictionary<string, List<(string Id, string Name)>> _sent = new();
        private int _checks;
        public string Url { get; }
        public string Trouble = "";
        public int Batches, Direct;
        public bool Cancelled;

        public FakeApi()
        {
            var free = new TcpListener(IPAddress.Loopback, 0);
            free.Start();
            Url = $"http://127.0.0.1:{((IPEndPoint)free.LocalEndpoint).Port}";
            free.Stop();
            _http.Prefixes.Add(Url + "/");
            _http.Start();
            _ = Task.Run(async () => { while (_http.IsListening) Answer(await _http.GetContextAsync()); });
        }

        public void Dispose() => _http.Close();

        private void Answer(HttpListenerContext c)
        {
            var (status, body) = (200, "");
            try { body = Reply(c.Request); }
            catch (Exception ex) { (status, body) = (400, JsonSerializer.Serialize(new { type = "error", error = new { type = "invalid_request_error", message = ex.Message } })); }
            c.Response.StatusCode = status;
            c.Response.ContentType = "application/json";
            c.Response.Close(Encoding.UTF8.GetBytes(body), false);
        }

        private static void Require(bool ok, string what) { if (!ok) throw new Exception(what); }

        private string Reply(HttpListenerRequest r)
        {
            var path = r.Url!.AbsolutePath;
            var body = r.HasEntityBody ? JsonDocument.Parse(new StreamReader(r.InputStream).ReadToEnd()).RootElement : default;
            if (path == "/v1/messages")
            {
                Direct++;
                Require(body.TryGetProperty("fallbacks", out _), "expected fallbacks");
                return Message(NameIn(body), "end_turn");
            }
            if (path == "/v1/messages/batches")
            {
                Require(Trouble != "rejected", "no batches today");
                var id = $"batch{++Batches}";
                _sent[id] = body.GetProperty("requests").EnumerateArray().Select(q =>
                {
                    var p = q.GetProperty("params");
                    Require(!p.TryGetProperty("fallbacks", out _), "fallbacks aren't allowed in a batch");
                    if (Trouble != "slow") Require(p.GetProperty("output_config").GetProperty("format").GetProperty("type").GetString() == "json_schema", "expected a schema");
                    return (q.GetProperty("custom_id").GetString()!, Trouble == "slow" ? "" : NameIn(p));
                }).ToList();
                return Batch(id, "in_progress");
            }
            var parts = path.Split('/');
            if (path.EndsWith("/cancel")) { Cancelled = true; return Batch(parts[4], "canceling"); }
            if (path.EndsWith("/results"))
                return string.Join("\n", _sent[parts[4]].AsEnumerable().Reverse().Select(q => $$"""{"custom_id":"{{q.Id}}","result":{{Result(q.Name)}}}""")) + "\n";
            Require(Trouble != "flaky" || ++_checks > 2, "try again");
            return Batch(parts[4], Trouble == "slow" ? "in_progress" : "ended");
        }

        private static string NameIn(JsonElement request) =>
            request.GetProperty("messages")[0].GetProperty("content").GetString()!.Split('\n')[0]["Name: ".Length..].Split(',')[0];

        private string Result(string name) => Trouble switch
        {
            "errored" => """{"type":"errored","error":{"type":"error","request_id":null,"error":{"type":"invalid_request_error","message":"no"}}}""",
            "expired" => """{"type":"expired"}""",
            "refusal" => $$"""{"type":"succeeded","message":{{Message(name, "refusal")}}}""",
            "garbled" => $$"""{"type":"succeeded","message":{{Message(name, "end_turn").Replace("choice", "chioce")}}}""",
            _ => $$"""{"type":"succeeded","message":{{Message(name, "end_turn")}}}"""
        };

        private static string Message(string name, string stop) => JsonSerializer.Serialize(new
        {
            id = "msg", type = "message", role = "assistant", model = "claude-opus-5-6", stop_reason = stop, stop_sequence = (string?)null,
            content = new object[]
            {
                new { type = "thinking", thinking = "", signature = "x" },
                new { type = "text", text = JsonSerializer.Serialize(new { choice = "nothing", letter = "I am " + name, feeling = 0 }), citations = (object?)null }
            },
            usage = new { input_tokens = 1, output_tokens = 1 }
        });

        private string Batch(string id, string status) => JsonSerializer.Serialize(new
        {
            id, type = "message_batch", processing_status = status, created_at = DateTime.UtcNow, expires_at = DateTime.UtcNow.AddDays(1),
            archived_at = (DateTime?)null, cancel_initiated_at = (DateTime?)null, ended_at = (DateTime?)null,
            results_url = status == "ended" ? $"{Url}/v1/messages/batches/{id}/results" : null,
            request_counts = new { processing = 0, succeeded = 1, errored = 0, canceled = 0, expired = 0 }
        });
    }
}
