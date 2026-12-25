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

/// <summary>
/// The relay's retry rounds (default delays 2 s, 5 s, 15 s, 30 s, then 30 s), keep-alive pings,
/// retry budgets, cancellation and how gateways marked down are skipped. Waits run on
/// <see cref="AutoAdvancingTimeProvider"/>, so they take no real time.
/// </summary>
public sealed class AnthropicMessagesRelayRetryTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    private const string Overloaded = """{"type":"error","error":{"type":"overloaded_error","message":"Overloaded"}}""";
    private const string Invalid = """{"type":"error","error":{"type":"invalid_request_error","message":"max_tokens: too large"}}""";
    private const string CompleteReply = """{"id":"msg_1","type":"message","role":"assistant","content":[{"type":"text","text":"hi"}],"stop_reason":"end_turn","usage":{"input_tokens":12,"output_tokens":3}}""";

    private readonly IGatewayConfigurationRepository _repository = Substitute.For<IGatewayConfigurationRepository>();
    private readonly IRoutingHistoryStore _historyStore = Substitute.For<IRoutingHistoryStore>();
    private readonly List<RoutingHistoryEntry> _recorded = [];
    private readonly ScriptedUpstream _upstream = new();
    private readonly RecordingSink _sink = new();
    private readonly AutoAdvancingTimeProvider _clock = new(Start);
    private readonly InMemoryGatewayHealthRepository _health = new();
    private readonly RecordingEventRecorder _events;
    private readonly MessagesRelayOptions _options = new() { FirstEventTimeoutSeconds = 5, StreamIdleTimeoutSeconds = 5 };

    private readonly GatewayConfiguration _primary = Gateway("Primary", 1);
    private readonly GatewayConfiguration _backup = Gateway("Backup", 2);

    public AnthropicMessagesRelayRetryTests()
    {
        _events = new RecordingEventRecorder(_clock);
        _historyStore
            .When(store => store.AddAsync(Arg.Any<RoutingHistoryEntry>(), Arg.Any<CancellationToken>()))
            .Do(callInfo => _recorded.Add(callInfo.ArgAt<RoutingHistoryEntry>(0)));
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>()).Returns([_primary, _backup]);
    }

    private static GatewayConfiguration Gateway(string name, int priority) =>
        GatewayConfiguration.Create(
            name,
            AnthropicProviderTypes.Subscription,
            Priority.From(priority),
            "claude-opus-5-5",
            EffortLevel.High,
            ultraMode: false,
            new Dictionary<string, string> { ["oauthAccessToken"] = "secret-token" });

    private AnthropicMessagesRelay CreateSut() =>
        new(
            _repository,
            TestProviderTypePolicies.Create(),
            _upstream,
            _historyStore,
            new RecordingUsageRecorder(),
            TestHealthTrackers.Create(_health, _repository, _events, _clock),
            _events,
            Options.Create(_options),
            Options.Create(new SessionsOptions()),
            _clock,
            NullLogger<AnthropicMessagesRelay>.Instance);

    private static MessagesRelayRequest Request(bool stream = true) =>
        new(
            JsonNode.Parse($$"""
                {
                  "model": "claude-from-client",
                  "max_tokens": 1024,
                  "stream": {{(stream ? "true" : "false")}},
                  "messages": [{ "role": "user", "content": "List the files" }]
                }
                """)!.AsObject(),
            new AnthropicClientHeaders("2023-06-01", []));

    private Task RelayAsync(bool stream = true, CancellationToken cancellationToken = default) =>
        CreateSut().RelayMessagesAsync(Request(stream), _sink, cancellationToken);

    private int Pings => _sink.Events.Count(sseEvent => sseEvent.Event == "ping");

    private static JsonObject ErrorOf(ServerSentEvent sseEvent) => RecordingSink.Data(sseEvent)["error"]!.AsObject();

    private void MarkDown(GatewayConfiguration gateway, DateTimeOffset until) =>
        _health.Put(GatewayHealth.Rehydrate(gateway.Id, 0, 1, until, Start, Start, "HTTP 529", null, 0, 0));

    [Fact]
    public async Task Stream_EveryGatewayFailsTheFirstRound_OpensTheStreamWithAPing_AndTheNextRoundServes()
    {
        _upstream.InTurn("Primary", ScriptedUpstream.Status(529, Overloaded), ScriptedUpstream.Stream(Sse.TextReply("msg_1", 5, "Hello")));
        _upstream.Answers("Backup", 529, Overloaded);

        await RelayAsync();

        Assert.Equal([TimeSpan.FromSeconds(2)], _clock.Waits);
        Assert.Equal("ping", _sink.Events[0].Event);
        _sink.AssertWellFormed();
        Assert.Equal("Hello", _sink.TextOf(0));
        Assert.Equal(2, _upstream.RequestsTo("Primary").Count());
        var entry = Assert.Single(_recorded);
        Assert.Equal(RoutingOutcome.Succeeded, entry.Outcome);
        Assert.Equal(3, entry.Attempts.Count);
        Assert.Equal(
            [RelayEventKinds.RequestStarted, RelayEventKinds.AttemptFailed, RelayEventKinds.GatewaySwitched, RelayEventKinds.AttemptFailed,
             RelayEventKinds.RetryWait, RelayEventKinds.GatewaySwitched, RelayEventKinds.RequestCompleted],
            _events.Kinds);
    }

    [Fact]
    public async Task Stream_RoundDelaysFollowTheSchedule_LastOneRepeats_AndPingEveryTenSeconds()
    {
        _upstream.InTurn(
            "Primary",
            [.. Enumerable.Repeat(ScriptedUpstream.Status(529, Overloaded), 5), ScriptedUpstream.Stream(Sse.TextReply("msg_1", 5, "Hi"))]);
        _upstream.Answers("Backup", 503, Overloaded);

        await RelayAsync();

        // Rounds 1-5 failed: 2 s, 5 s, 15 s, 30 s, 30 s; waits longer than 10 s are sliced by pings.
        Assert.Equal(TimeSpan.FromSeconds(82), _clock.TotalWaited);
        Assert.All(_clock.Waits, wait => Assert.True(wait <= TimeSpan.FromSeconds(10)));
        Assert.Equal(5, _events.OfKind(RelayEventKinds.RetryWait).Count());
        Assert.Equal(5 + 1 + 2 + 2, Pings);
        _sink.AssertWellFormed();
    }

    [Fact]
    public async Task Stream_RetryBudgetSpent_EndsTheOpenStreamWithAnOverloadedErrorEvent()
    {
        _options.StreamMaxRetryDuration = TimeSpan.FromSeconds(20);
        _upstream.Answers("Primary", 529, Overloaded);
        _upstream.Answers("Backup", 529, Overloaded);

        await RelayAsync();

        Assert.Equal(TimeSpan.FromSeconds(20), _clock.TotalWaited);
        Assert.Null(_sink.Reply);
        var error = _sink.Events[^1];
        Assert.Equal("error", error.Event);
        Assert.Equal("overloaded_error", (string?)ErrorOf(error)["type"]);
        Assert.Equal(
            "Gave up after retrying for 00:00:20. All Anthropic gateways failed: Primary: HTTP 529; Backup: HTTP 529",
            (string?)ErrorOf(error)["message"]);
        Assert.Equal(RoutingOutcome.Failed, Assert.Single(_recorded).Outcome);
        Assert.Equal(RelayEventKinds.RequestFailed, _events.Kinds.Last());
    }

    [Fact]
    public async Task Stream_RequestRejectedAfterTheStreamOpened_IsSentAsAnErrorEvent()
    {
        _upstream.InTurn("Primary", ScriptedUpstream.Status(529, Overloaded), ScriptedUpstream.Status(400, Invalid));
        _upstream.Answers("Backup", 529, Overloaded);

        await RelayAsync();

        Assert.Null(_sink.Reply);
        Assert.Equal(["ping", "error"], _sink.EventNames);
        Assert.Equal("invalid_request_error", (string?)ErrorOf(_sink.Events[^1])["type"]);
        Assert.Equal("max_tokens: too large", (string?)ErrorOf(_sink.Events[^1])["message"]);
        var failed = Assert.Single(_events.OfKind(RelayEventKinds.RequestFailed));
        Assert.Equal("Rejected by Primary: HTTP 400", failed.Detail);
    }

    [Fact]
    public async Task Stream_FirstRoundRejection_IsStillRepliedVerbatimWithoutWaiting()
    {
        _upstream.Answers("Primary", 413, Invalid);

        await RelayAsync();

        Assert.Equal(413, _sink.Reply!.StatusCode);
        Assert.Empty(_sink.Events);
        Assert.Empty(_clock.Waits);
    }

    [Fact]
    public async Task NonStream_RetriesWithoutPings_UntilAGatewayAnswers()
    {
        _upstream.InTurn("Primary", ScriptedUpstream.Status(529, Overloaded), ScriptedUpstream.Status(502), ScriptedUpstream.Status(200, CompleteReply));
        _upstream.Answers("Backup", 429, Overloaded);

        await RelayAsync(stream: false);

        Assert.Equal([TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5)], _clock.Waits);
        Assert.Equal(200, _sink.Reply!.StatusCode);
        Assert.Equal(CompleteReply, _sink.Reply.Body);
        Assert.Empty(_sink.Events);
        var completed = Assert.Single(_events.OfKind(RelayEventKinds.RequestCompleted));
        Assert.Equal((12, 3), (completed.InputTokens, completed.OutputTokens));
    }

    [Fact]
    public async Task NonStream_GivesUpAfterFiveMinutes_WithTheUsualOverloadedReply()
    {
        _upstream.Answers("Primary", 529, Overloaded);
        _upstream.Answers("Backup", 529, Overloaded);

        await RelayAsync(stream: false);

        Assert.Equal(TimeSpan.FromMinutes(5), _clock.TotalWaited);
        Assert.Equal(529, _sink.Reply!.StatusCode);
        var error = JsonNode.Parse(_sink.Reply.Body!)!["error"]!;
        Assert.Equal("overloaded_error", (string?)error["type"]);
        Assert.StartsWith("Gave up after retrying for 00:05:00. All Anthropic gateways failed:", (string?)error["message"]);
    }

    [Fact]
    public async Task CountTokens_UsesTheRetryLoop_ButRecordsNoRequestEvents()
    {
        _upstream.InTurn("Primary", ScriptedUpstream.Status(529, Overloaded), ScriptedUpstream.Status(200, """{"input_tokens":42}"""));
        _upstream.Answers("Backup", 529, Overloaded);

        await CreateSut().RelayCountTokensAsync(Request(stream: false), _sink);

        Assert.Equal(200, _sink.Reply!.StatusCode);
        Assert.Equal([TimeSpan.FromSeconds(2)], _clock.Waits);
        Assert.Empty(_events.Events);
        Assert.Empty(_recorded);
    }

    [Fact]
    public async Task ClientGoesAwayWhileWaiting_StopsTheLoop()
    {
        using var client = new CancellationTokenSource();
        _sink.AfterWrite = sseEvent =>
        {
            if (sseEvent.Event == "ping")
                client.Cancel();
        };
        _upstream.Answers("Primary", 529, Overloaded);
        _upstream.Answers("Backup", 529, Overloaded);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RelayAsync(cancellationToken: client.Token));

        Assert.Equal(2, _upstream.Requests.Count);
        Assert.Empty(_recorded);
        Assert.Equal("The client disconnected.", _events.OfKind(RelayEventKinds.RequestFailed).Single().Detail);
    }

    [Fact]
    public async Task DownGateway_IsSkipped()
    {
        MarkDown(_primary, Start.AddMinutes(1));
        _upstream.Streams("Backup", Sse.TextReply("msg_b", 2, "From backup"));

        await RelayAsync();

        Assert.Empty(_upstream.RequestsTo("Primary"));
        Assert.Equal("From backup", _sink.TextOf(0));
        Assert.Single(Assert.Single(_recorded).Attempts);
    }

    [Fact]
    public async Task EveryGatewayDown_WaitsUntilTheFirstIsBack_NeverLongerThanTheRoundDelay()
    {
        MarkDown(_primary, Start.AddSeconds(60));
        MarkDown(_backup, Start.AddSeconds(90));
        _upstream.Streams("Primary", Sse.TextReply("msg_p", 2, "Back again"));

        await RelayAsync();

        // 2 + 5 + 15 + 30 = 52 s of round delays, then 8 s until the primary is back.
        Assert.Equal(TimeSpan.FromSeconds(60), _clock.TotalWaited);
        Assert.Single(_upstream.Requests);
        Assert.Equal("Back again", _sink.TextOf(0));
        Assert.Contains("every active gateway is marked down", _events.OfKind(RelayEventKinds.RetryWait).First().Detail);
    }

    [Fact]
    public async Task EveryGatewayDown_AndTheNonStreamBudgetSpent_RepliesOverloadedNamingTheDownGateways()
    {
        _options.NonStreamMaxRetryDuration = TimeSpan.FromSeconds(3);
        MarkDown(_primary, Start.AddMinutes(10));
        MarkDown(_backup, Start.AddMinutes(10));

        await RelayAsync(stream: false);

        Assert.Empty(_upstream.Requests);
        Assert.Equal(529, _sink.Reply!.StatusCode);
        var message = (string?)JsonNode.Parse(_sink.Reply.Body!)!["error"]!["message"];
        Assert.Contains("every active one is marked down", message);
        Assert.Contains("Primary: marked down until 12:10:00 UTC (trip 1 of 3): HTTP 529", message);
    }

    [Fact]
    public async Task RetryDelaysEmpty_DisablesTheLoop()
    {
        _options.RetryDelays = "";
        _upstream.Answers("Primary", 529, Overloaded);
        _upstream.Answers("Backup", 529, Overloaded);

        await RelayAsync();

        Assert.Empty(_clock.Waits);
        Assert.Equal(529, _sink.Reply!.StatusCode);
    }
}
