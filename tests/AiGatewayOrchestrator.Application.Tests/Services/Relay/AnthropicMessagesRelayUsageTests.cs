using System.Text.Json.Nodes;
using AiGatewayOrchestrator.Application.Configuration;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Application.Tests.Services.Health;
using AiGatewayOrchestrator.Application.Tests.Services.Usage;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services.Relay;

/// <summary>Tokens of relayed calls: per attempt in the usage recorder, per call in the history entry.</summary>
public sealed class AnthropicMessagesRelayUsageTests
{
    private readonly IGatewayConfigurationRepository _repository = Substitute.For<IGatewayConfigurationRepository>();
    private readonly IRoutingHistoryStore _historyStore = Substitute.For<IRoutingHistoryStore>();
    private readonly ScriptedUpstream _upstream = new();
    private readonly RecordingSink _sink = new();
    private readonly RecordingUsageRecorder _usage = new();
    private readonly RecordingEventRecorder _events = new();
    private readonly List<RoutingHistoryEntry> _recorded = [];

    public AnthropicMessagesRelayUsageTests()
    {
        _historyStore
            .When(store => store.AddAsync(Arg.Any<RoutingHistoryEntry>(), Arg.Any<CancellationToken>()))
            .Do(callInfo => _recorded.Add(callInfo.ArgAt<RoutingHistoryEntry>(0)));
        UseGateways(Gateway("Primary", 1, "model-a"), Gateway("Backup", 2, "model-b"));
    }

    private AnthropicMessagesRelay CreateSut() =>
        new(
            _repository,
            TestProviderTypePolicies.Create(),
            _upstream,
            _historyStore,
            _usage,
            TestHealthTrackers.Create(new InMemoryGatewayHealthRepository(), _repository, _events, TimeProvider.System),
            _events,
            Options.Create(new MessagesRelayOptions { FirstEventTimeoutSeconds = 5, StreamIdleTimeoutSeconds = 5, RetryDelays = "" }),
            Options.Create(new SessionsOptions()),
            TimeProvider.System,
            NullLogger<AnthropicMessagesRelay>.Instance);

    private static GatewayConfiguration Gateway(string name, int priority, string modelId, params string[] fallbackModelIds) =>
        GatewayConfiguration.Create(
            name,
            AnthropicProviderTypes.Subscription,
            Priority.From(priority),
            modelId,
            EffortLevel.High,
            ultraMode: false,
            new Dictionary<string, string> { ["oauthAccessToken"] = "token" },
            fallbackModelIds: fallbackModelIds);

    private void UseGateways(params GatewayConfiguration[] gateways) =>
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>()).Returns(gateways.ToList());

    private static MessagesRelayRequest Request(bool stream) =>
        new(
            new JsonObject
            {
                ["model"] = "claude-from-client",
                ["max_tokens"] = 1024,
                ["stream"] = stream,
                ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = "hi" }),
            },
            new AnthropicClientHeaders("2023-06-01", []));

    private Task RelayAsync(bool stream = true, CancellationToken cancellationToken = default) =>
        CreateSut().RelayMessagesAsync(Request(stream), _sink, cancellationToken);

    private static ServerSentEvent Start(string usage) =>
        new("message_start", $$$"""{"type":"message_start","message":{"id":"msg_1","type":"message","role":"assistant","content":[],"usage":{{{usage}}}}}""");

    private static ServerSentEvent Delta(string usage) =>
        new("message_delta", $$"""{"type":"message_delta","delta":{"stop_reason":"end_turn","stop_sequence":null},"usage":{{usage}}}""");

    private static ServerSentEvent[] Reply(ServerSentEvent start, params ServerSentEvent[] deltas) =>
        [start, Sse.TextStart(0), Sse.TextDelta(0, "Hi"), Sse.BlockStop(0), .. deltas, Sse.MessageStop()];

    private static ServerSentEvent[] HalfReply(ServerSentEvent start) => [start, Sse.TextStart(0), Sse.TextDelta(0, "Half")];

    private void AssertHistoryTokens(int? input, int? cacheRead, int? cacheWrite, int? output)
    {
        var entry = Assert.Single(_recorded);
        Assert.Equal((input, cacheRead, cacheWrite, output), (entry.InputTokens, entry.CacheReadTokens, entry.CacheWriteTokens, entry.TokensUsed));
    }

    [Fact]
    public async Task NonStream_RecordsEveryCountOfTheReply()
    {
        _upstream.Answers("Primary", 200, """{"id":"msg_1","usage":{"input_tokens":3,"cache_read_input_tokens":500,"cache_creation_input_tokens":20,"output_tokens":17}}""");

        await RelayAsync(stream: false);

        Assert.Equal(["Primary/model-a x1 3/500/20/17"], _usage.Lines);
        AssertHistoryTokens(3, 500, 20, 17);
    }

    [Fact]
    public async Task NonStream_ReplyWithoutUsage_CountsTheRequestAndLeavesHistoryUnknown()
    {
        _upstream.Answers("Primary", 200, """{"id":"msg_1"}""");

        await RelayAsync(stream: false);

        Assert.Equal(["Primary/model-a x1 0/0/0/0"], _usage.Lines);
        AssertHistoryTokens(null, null, null, 0);
    }

    [Theory]
    [InlineData("\"12\"")]
    [InlineData("-5")]
    [InlineData("1.5")]
    [InlineData("99999999999")]
    [InlineData("null")]
    [InlineData("{}")]
    public async Task NonStream_UnusableCount_IsUnknownAndNeverFailsTheReply(string count)
    {
        _upstream.Answers("Primary", 200, $$$"""{"id":"msg_1","usage":{"input_tokens":{{{count}}},"output_tokens":4}}""");

        await RelayAsync(stream: false);

        Assert.Equal(200, _sink.Reply!.StatusCode);
        Assert.Equal(["Primary/model-a x1 0/0/0/4"], _usage.Lines);
        AssertHistoryTokens(null, null, null, 4);
    }

    [Theory]
    // Input and cache in message_start only, as Anthropic did at first.
    [InlineData("""{"input_tokens":25,"cache_read_input_tokens":300,"cache_creation_input_tokens":40,"output_tokens":1}""", """{"output_tokens":9}""")]
    // Zeros in message_start, the real values in message_delta.
    [InlineData("""{"input_tokens":0,"cache_read_input_tokens":0,"cache_creation_input_tokens":0,"output_tokens":0}""", """{"input_tokens":25,"cache_read_input_tokens":300,"cache_creation_input_tokens":40,"output_tokens":9}""")]
    [InlineData("{}", """{"input_tokens":25,"cache_read_input_tokens":300,"cache_creation_input_tokens":40,"output_tokens":9}""")]
    // The same values twice: never added together.
    [InlineData("""{"input_tokens":25,"cache_read_input_tokens":300,"cache_creation_input_tokens":40,"output_tokens":1}""", """{"input_tokens":25,"cache_read_input_tokens":300,"cache_creation_input_tokens":40,"output_tokens":9}""")]
    // A smaller value in message_delta does not replace the larger one.
    [InlineData("""{"input_tokens":25,"cache_read_input_tokens":300,"cache_creation_input_tokens":40,"output_tokens":1}""", """{"input_tokens":0,"cache_read_input_tokens":0,"output_tokens":9}""")]
    public async Task Stream_TakesTheLargerValueOfEachCount(string startUsage, string deltaUsage)
    {
        _upstream.Streams("Primary", Reply(Start(startUsage), Delta(deltaUsage)));

        await RelayAsync();

        Assert.Equal(["Primary/model-a x1 25/300/40/9"], _usage.Lines);
        AssertHistoryTokens(25, 300, 40, 9);
    }

    [Fact]
    public async Task Stream_SeveralMessageDeltas_OutputIsCumulativeNotSummed()
    {
        _upstream.Streams("Primary", Reply(Start("""{"input_tokens":5}"""), Delta("""{"output_tokens":4}"""), Delta("""{"output_tokens":10}""")));

        await RelayAsync();

        Assert.Equal(["Primary/model-a x1 5/0/0/10"], _usage.Lines);
        AssertHistoryTokens(5, null, null, 10);
    }

    [Fact]
    public async Task Stream_ForwardsTheUpstreamUsageUnchanged()
    {
        var start = Start("""{"input_tokens":0,"output_tokens":0}""");
        var delta = Delta("""{"input_tokens":25,"output_tokens":9}""");
        _upstream.Streams("Primary", Reply(start, delta));

        await RelayAsync();

        Assert.Equal(start, _sink.Events[0]);
        Assert.Equal(delta, _sink.Events[^2]);
    }

    [Fact]
    public async Task Stream_Takeover_AttributesTokensToTheGatewayThatUsedThem()
    {
        _upstream.StreamsThenDrops("Primary", HalfReply(Start("""{"input_tokens":10,"cache_read_input_tokens":100,"output_tokens":1}""")));
        _upstream.Streams("Backup", Reply(Start("""{"input_tokens":12,"cache_creation_input_tokens":110}"""), Delta("""{"output_tokens":7}""")));

        await RelayAsync();

        Assert.Equal(["Primary/model-a x0 10/100/0/0", "Backup/model-b x1 12/0/110/7"], _usage.Lines);
        AssertHistoryTokens(22, 100, 110, 7);
    }

    [Fact]
    public async Task Stream_ServedByAFallbackModel_CountsForThatModel()
    {
        UseGateways(Gateway("Primary", 1, "model-a", "model-a2"));
        _upstream.ScriptModel("Primary", "model-a", ScriptedUpstream.Status(429));
        _upstream.ScriptModel("Primary", "model-a2", ScriptedUpstream.Stream(Reply(Start("""{"input_tokens":3}"""), Delta("""{"output_tokens":2}"""))));

        await RelayAsync();

        Assert.Equal(["Primary/model-a2 x1 3/0/0/2"], _usage.Lines);
    }

    [Fact]
    public async Task Stream_FinishedAfterToolUse_CountsAsServedByTheInterruptedGateway()
    {
        _upstream.StreamsThenDrops("Primary",
        [
            Start("""{"input_tokens":10}"""),
            Sse.ToolUseStart(0, "toolu_1"),
            Sse.InputJsonDelta(0, "{}"),
            Sse.BlockStop(0),
        ]);

        await RelayAsync();

        Assert.Equal(["Primary/model-a x1 10/0/0/0"], _usage.Lines);
        Assert.Equal(0, RecordingSink.Data(_sink.Events[^2])["usage"]!["output_tokens"]!.GetValue<int>());
    }

    [Fact]
    public async Task Stream_DropAfterMessageDelta_CountsAsServed()
    {
        _upstream.StreamsThenDrops("Primary", [.. HalfReply(Start("""{"input_tokens":10}""")), Delta("""{"output_tokens":5}""")]);

        await RelayAsync();

        Assert.Equal(["Primary/model-a x1 10/0/0/5"], _usage.Lines);
    }

    [Fact]
    public async Task Stream_EveryGatewayInterrupted_CountsTokensWithoutARequest()
    {
        _upstream.StreamsThenDrops("Primary", HalfReply(Start("""{"input_tokens":10}""")));
        _upstream.Answers("Backup", 529, "{}");

        await RelayAsync();

        Assert.Equal(["Primary/model-a x0 10/0/0/0"], _usage.Lines);
        Assert.Equal(RoutingOutcome.Failed, Assert.Single(_recorded).Outcome);
        AssertHistoryTokens(10, null, null, null);
    }

    [Theory]
    [InlineData(true, 529)]
    [InlineData(false, 529)]
    [InlineData(true, 400)]
    [InlineData(false, 400)]
    public async Task FailedOrRejectedCall_RecordsNoUsage(bool stream, int status)
    {
        _upstream.Answers("Primary", status, """{"type":"error","error":{"type":"api_error","message":"no"}}""");
        _upstream.Answers("Backup", status, """{"type":"error","error":{"type":"api_error","message":"no"}}""");

        await RelayAsync(stream);

        Assert.Empty(_usage.Lines);
        AssertHistoryTokens(null, null, null, null);
    }

    [Fact]
    public async Task Stream_ClientDisconnects_TokensAlreadyReportedAreCounted()
    {
        using var client = new CancellationTokenSource();
        _upstream.StreamsThenHangs("Primary", HalfReply(Start("""{"input_tokens":10,"cache_read_input_tokens":90}""")));
        _sink.AfterWrite = sseEvent =>
        {
            if (sseEvent.Event == "content_block_delta")
                client.Cancel();
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RelayAsync(cancellationToken: client.Token));

        Assert.Equal(["Primary/model-a x0 10/90/0/0"], _usage.Lines);
        Assert.Empty(_recorded);
    }

    [Fact]
    public async Task CountTokens_IsNotUsage()
    {
        _upstream.Answers("Primary", 200, """{"input_tokens":42,"usage":{"input_tokens":42}}""");

        await CreateSut().RelayCountTokensAsync(Request(stream: false), _sink);

        Assert.Equal(200, _sink.Reply!.StatusCode);
        Assert.Empty(_usage.Lines);
        Assert.Empty(_recorded);
    }
}
