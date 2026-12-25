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

/// <summary>Per-gateway fallback models: a gateway's models are tried in order before the next gateway.</summary>
public sealed class AnthropicMessagesRelayFallbackModelsTests
{
    private const string ModelErrorBody = """{"type":"error","error":{"type":"invalid_request_error","message":"model: unknown model 'model-a'"}}""";

    private readonly IGatewayConfigurationRepository _repository = Substitute.For<IGatewayConfigurationRepository>();
    private readonly IRoutingHistoryStore _historyStore = Substitute.For<IRoutingHistoryStore>();
    private readonly ScriptedUpstream _upstream = new();
    private readonly RecordingSink _sink = new();
    private readonly List<RoutingHistoryEntry> _recorded = [];
    // No retry rounds: one pass over the candidates.
    private readonly MessagesRelayOptions _options = new() { FirstEventTimeoutSeconds = 5, StreamIdleTimeoutSeconds = 5, RetryDelays = "" };
    private readonly InMemoryGatewayHealthRepository _health = new();
    private readonly RecordingEventRecorder _events = new();

    private readonly GatewayConfiguration _primary = CreateGateway("Primary", 1, "model-a", "model-b", "model-c");
    private readonly GatewayConfiguration _backup = CreateGateway("Backup", 2, "model-z");

    public AnthropicMessagesRelayFallbackModelsTests()
    {
        _historyStore
            .When(store => store.AddAsync(Arg.Any<RoutingHistoryEntry>(), Arg.Any<CancellationToken>()))
            .Do(callInfo => _recorded.Add(callInfo.ArgAt<RoutingHistoryEntry>(0)));
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>()).Returns(new List<GatewayConfiguration> { _primary, _backup });
    }

    private static GatewayConfiguration CreateGateway(string name, int priority, string modelId, params string[] fallbackModelIds) =>
        GatewayConfiguration.Create(
            name,
            AnthropicProviderTypes.Subscription,
            Priority.From(priority),
            modelId,
            EffortLevel.High,
            ultraMode: false,
            new Dictionary<string, string> { ["oauthAccessToken"] = "token" },
            fallbackModelIds: fallbackModelIds);

    private AnthropicMessagesRelay CreateSut() =>
        new(
            _repository,
            TestProviderTypePolicies.Create(null),
            _upstream,
            _historyStore,
            new RecordingUsageRecorder(),
            TestHealthTrackers.Create(_health, _repository, _events, TimeProvider.System),
            _events,
            Options.Create(_options),
            Options.Create(new SessionsOptions()),
            TimeProvider.System,
            NullLogger<AnthropicMessagesRelay>.Instance);

    private static JsonObject Body(bool stream) =>
        JsonNode.Parse($$"""
            {
              "model": "claude-from-client",
              "max_tokens": 1024,
              "stream": {{(stream ? "true" : "false")}},
              "messages": [{ "role": "user", "content": [{ "type": "text", "text": "List the files" }] }]
            }
            """)!.AsObject();

    private Task RelayAsync(bool stream) =>
        CreateSut().RelayMessagesAsync(
            new MessagesRelayRequest(Body(stream), new AnthropicClientHeaders("2023-06-01", [])),
            _sink);

    private void Answers(string gateway, string model, int status, string body = "{}") =>
        _upstream.ScriptModel(gateway, model, ScriptedUpstream.Status(status, body));

    private void Streams(string gateway, string model, string text) =>
        _upstream.ScriptModel(gateway, model, ScriptedUpstream.Stream(Sse.TextReply($"msg_{model}", 5, text)));

    private RoutingHistoryEntry Entry => Assert.Single(_recorded);

    private GatewayHealth HealthOf(GatewayConfiguration gateway) => _health.Of(gateway.Id);

    // ---- non-streamed -------------------------------------------------------------------

    [Fact]
    public async Task NonStream_403OnThePrimaryModel_IsServedByTheSameGatewaysFallback()
    {
        Answers("Primary", "model-a", 403);
        Answers("Primary", "model-b", 200, """{"id":"msg_b","usage":{"input_tokens":3,"output_tokens":7}}""");

        await RelayAsync(stream: false);

        Assert.Equal(200, _sink.Reply!.StatusCode);
        Assert.Equal(["Primary/model-a", "Primary/model-b"], _upstream.SentModels);
        Assert.Equal("Primary", Entry.ServedByGatewayName);
        Assert.Equal("model-b", Entry.ModelUsed);
        Assert.Equal(["model-a", "model-b"], Entry.Attempts.Select(attempt => attempt.ModelId));
        Assert.Equal(["HTTP 403", null], Entry.Attempts.Select(attempt => attempt.FailureMessage));
    }

    [Fact]
    public async Task NonStream_IntermediateModelFailure_IsNotReportedToHealth()
    {
        Answers("Primary", "model-a", 429);
        Answers("Primary", "model-b", 200);

        await RelayAsync(stream: false);

        Assert.Equal(0, HealthOf(_primary).ConsecutiveFailures);
        Assert.Null(HealthOf(_primary).LastFailureReason);
        Assert.NotNull(HealthOf(_primary).LastSuccessAt);
    }

    [Fact]
    public async Task NonStream_401SkipsTheGatewaysFallbacks_AndIsReported()
    {
        Answers("Primary", "model-a", 401);
        Answers("Backup", "model-z", 200);

        await RelayAsync(stream: false);

        Assert.Equal(200, _sink.Reply!.StatusCode);
        Assert.Equal(["Primary/model-a", "Backup/model-z"], _upstream.SentModels);
        Assert.Equal(1, HealthOf(_primary).ConsecutiveFailures);
        Assert.Equal("HTTP 401", HealthOf(_primary).LastFailureReason);
    }

    [Fact]
    public async Task NonStream_NetworkErrorSkipsTheGatewaysFallbacks()
    {
        _upstream.ScriptModel("Primary", "model-a", _ => Task.FromException<UpstreamReply>(new UpstreamUnreachableException()));
        Answers("Backup", "model-z", 200);

        await RelayAsync(stream: false);

        Assert.Equal(["Primary/model-a", "Backup/model-z"], _upstream.SentModels);
    }

    [Fact]
    public async Task NonStream_EveryModelFailing_MovesOnToTheNextGateway_ReportingOnlyTheLastFailure()
    {
        Answers("Primary", "model-a", 404);
        Answers("Primary", "model-b", 429);
        Answers("Primary", "model-c", 529);
        Answers("Backup", "model-z", 200);

        await RelayAsync(stream: false);

        Assert.Equal(200, _sink.Reply!.StatusCode);
        Assert.Equal(["Primary/model-a", "Primary/model-b", "Primary/model-c", "Backup/model-z"], _upstream.SentModels);
        Assert.Equal(["model-a", "model-b", "model-c", "model-z"], Entry.Attempts.Select(attempt => attempt.ModelId));
        Assert.Equal("Backup", Entry.ServedByGatewayName);
        Assert.Equal(1, HealthOf(_primary).ConsecutiveFailures);
        Assert.Equal("HTTP 529", HealthOf(_primary).LastFailureReason);
    }

    [Fact]
    public async Task NonStream_EverythingFailing_SummaryNamesEachModel()
    {
        Answers("Primary", "model-a", 404);
        Answers("Primary", "model-b", 404);
        Answers("Primary", "model-c", 500);
        Answers("Backup", "model-z", 500);

        await RelayAsync(stream: false);

        Assert.Equal(529, _sink.Reply!.StatusCode);
        Assert.Contains("Primary (model-a): HTTP 404; Primary (model-b): HTTP 404; Primary (model-c): HTTP 500; Backup: HTTP 500", _sink.Reply.Body);
        Assert.Equal(RoutingOutcome.Failed, Entry.Outcome);
    }

    [Fact]
    public async Task NonStream_400MentioningTheModel_TriesTheNextModel()
    {
        Answers("Primary", "model-a", 400, ModelErrorBody);
        Answers("Primary", "model-b", 200);

        await RelayAsync(stream: false);

        Assert.Equal(200, _sink.Reply!.StatusCode);
        Assert.Equal(["Primary/model-a", "Primary/model-b"], _upstream.SentModels);
    }

    [Fact]
    public async Task NonStream_400NotAboutTheModel_IsStillReturnedVerbatim()
    {
        const string body = """{"type":"error","error":{"type":"invalid_request_error","message":"max_tokens: too large"}}""";
        Answers("Primary", "model-a", 400, body);

        await RelayAsync(stream: false);

        Assert.Equal(new RelayReply(400, body, "application/json"), _sink.Reply);
        Assert.Equal(["Primary/model-a"], _upstream.SentModels);
        Assert.Equal(RoutingOutcome.Failed, Entry.Outcome);
    }

    [Fact]
    public async Task NonStream_GatewayWithoutFallbacks_403MovesOnToTheNextGatewayAndIsReported()
    {
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>()).Returns(new List<GatewayConfiguration> { _backup, _primary });
        Answers("Backup", "model-z", 403);
        Answers("Primary", "model-a", 200);

        await RelayAsync(stream: false);

        Assert.Equal(["Backup/model-z", "Primary/model-a"], _upstream.SentModels);
        Assert.Equal(1, HealthOf(_backup).ConsecutiveFailures);
    }

    [Fact]
    public async Task NonStream_TimelineRecordsTheModelOfEachAttempt()
    {
        Answers("Primary", "model-a", 404);
        Answers("Primary", "model-b", 200);

        await RelayAsync(stream: false);

        var failed = Assert.Single(_events.OfKind(RelayEventKinds.AttemptFailed));
        Assert.Equal(("Primary", "model-a", "HTTP 404"), (failed.GatewayName, failed.Model, failed.Detail));
        Assert.Equal("model-b", Assert.Single(_events.OfKind(RelayEventKinds.RequestCompleted)).Model);
        Assert.Empty(_events.OfKind(RelayEventKinds.GatewaySwitched));
    }

    // ---- streamed -----------------------------------------------------------------------

    [Fact]
    public async Task Stream_403OnThePrimaryModel_IsStreamedByTheSameGatewaysFallback()
    {
        Answers("Primary", "model-a", 403);
        Streams("Primary", "model-b", "from b");

        await RelayAsync(stream: true);

        _sink.AssertWellFormed();
        Assert.Equal("from b", _sink.TextOf(0));
        Assert.Equal(["Primary/model-a", "Primary/model-b"], _upstream.SentModels);
        Assert.All(_upstream.Requests, request => Assert.True(request.Stream));
        Assert.Equal("model-b", Entry.ModelUsed);
        Assert.Equal(["model-a", "model-b"], Entry.Attempts.Select(attempt => attempt.ModelId));
        Assert.Null(HealthOf(_primary).LastFailureReason);
    }

    [Fact]
    public async Task Stream_401SkipsTheGatewaysFallbacks()
    {
        Answers("Primary", "model-a", 401);
        Streams("Backup", "model-z", "from z");

        await RelayAsync(stream: true);

        _sink.AssertWellFormed();
        Assert.Equal("from z", _sink.TextOf(0));
        Assert.Equal(["Primary/model-a", "Backup/model-z"], _upstream.SentModels);
        Assert.Equal(1, HealthOf(_primary).ConsecutiveFailures);
    }

    [Fact]
    public async Task Stream_EveryModelFailing_MovesOnToTheNextGateway_ReportingOnlyTheLastFailure()
    {
        Answers("Primary", "model-a", 404);
        Answers("Primary", "model-b", 529);
        Answers("Primary", "model-c", 403);
        Streams("Backup", "model-z", "from z");

        await RelayAsync(stream: true);

        _sink.AssertWellFormed();
        Assert.Equal(["Primary/model-a", "Primary/model-b", "Primary/model-c", "Backup/model-z"], _upstream.SentModels);
        Assert.Equal(["model-a", "model-b", "model-c", "model-z"], Entry.Attempts.Select(attempt => attempt.ModelId));
        Assert.Equal(1, HealthOf(_primary).ConsecutiveFailures);
        Assert.Equal("HTTP 403", HealthOf(_primary).LastFailureReason);
    }

    [Fact]
    public async Task Stream_400NotAboutTheModel_IsStillReturnedVerbatim()
    {
        Answers("Primary", "model-a", 400, """{"type":"error"}""");

        await RelayAsync(stream: true);

        Assert.Equal(400, _sink.Reply!.StatusCode);
        Assert.Equal(["Primary/model-a"], _upstream.SentModels);
    }

    [Fact]
    public async Task Stream_DropMidStream_IsAGatewayFailure_SoTheNextGatewayTakesOver()
    {
        _upstream.ScriptModel("Primary", "model-a", ScriptedUpstream.StreamThenDrop(Sse.MessageStart("msg_a"), Sse.TextStart(0), Sse.TextDelta(0, "Hello ")));
        Streams("Backup", "model-z", "world");

        await RelayAsync(stream: true);

        _sink.AssertWellFormed();
        Assert.Equal("Hello world", _sink.TextOf(0));
        Assert.Equal(["Primary/model-a", "Backup/model-z"], _upstream.SentModels);
    }

    // A takeover attempt that fails on its model moves to the same gateway's next model, which
    // continues the reply with the same continuation body.
    [Fact]
    public async Task Stream_TakeoverMovesAcrossModelsOfTheSameGateway()
    {
        var single = CreateGateway("Single", 1, "model-x");
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>()).Returns(new List<GatewayConfiguration> { single, _primary });
        _upstream.ScriptModel("Single", "model-x", ScriptedUpstream.StreamThenDrop(Sse.MessageStart("msg_x"), Sse.TextStart(0), Sse.TextDelta(0, "Hello ")));
        Answers("Primary", "model-a", 404);
        Streams("Primary", "model-b", "world");

        await RelayAsync(stream: true);

        _sink.AssertWellFormed();
        Assert.Equal("Hello world", _sink.TextOf(0));
        Assert.Equal(["Single/model-x", "Primary/model-a", "Primary/model-b"], _upstream.SentModels);
        Assert.True(JsonNode.DeepEquals(_upstream.Requests[1].Body, _upstream.Requests[2].Body));
        Assert.Equal(3, _upstream.Requests[2].Body["messages"]!.AsArray().Count);
        Assert.Equal(["model-x", "model-a", "model-b"], Entry.Attempts.Select(attempt => attempt.ModelId));
        Assert.Equal("Primary", Entry.ServedByGatewayName);
        Assert.Equal("model-b", Entry.ModelUsed);

        var takeovers = _events.OfKind(RelayEventKinds.Takeover).ToList();
        Assert.Equal(["model-a", "model-b"], takeovers.Select(takeover => takeover.Model));
    }

    // No HTTP status, and a message that mentions the model: still a gateway-level failure.
    private sealed class UpstreamUnreachableException()
        : Domain.Exceptions.GatewayProviderException("Anthropic gateway could not be reached while asking for model-a");
}
