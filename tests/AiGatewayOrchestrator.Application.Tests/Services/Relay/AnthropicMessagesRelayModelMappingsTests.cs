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

/// <summary>Per-gateway model mappings: a matching client-requested model puts the mapped model before the gateway's own.</summary>
public sealed class AnthropicMessagesRelayModelMappingsTests
{
    private const string HaikuRequest = "claude-haiku-4-5-20251001";
    private const string OpusRequest = "claude-opus-5-5";

    private readonly IGatewayConfigurationRepository _repository = Substitute.For<IGatewayConfigurationRepository>();
    private readonly IRoutingHistoryStore _historyStore = Substitute.For<IRoutingHistoryStore>();
    private readonly ScriptedUpstream _upstream = new();
    private readonly RecordingSink _sink = new();
    private readonly List<RoutingHistoryEntry> _recorded = [];
    // No retry rounds unless a test asks for them: one pass over the candidates.
    private readonly MessagesRelayOptions _options = new() { FirstEventTimeoutSeconds = 5, StreamIdleTimeoutSeconds = 5, RetryDelays = "" };
    private readonly InMemoryGatewayHealthRepository _health = new();
    private readonly RecordingEventRecorder _events = new();
    private readonly RecordingUsageRecorder _usage = new();
    private readonly AutoAdvancingTimeProvider _clock = new(new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero));

    private readonly GatewayConfiguration _primary = CreateGateway("Primary", 1, "model-a", ["model-b"], new ModelMapping("haiku", "small-1"));
    private readonly GatewayConfiguration _backup = CreateGateway("Backup", 2, "model-z", [], new ModelMapping("HAIKU", "small-2"));

    public AnthropicMessagesRelayModelMappingsTests()
    {
        _historyStore
            .When(store => store.AddAsync(Arg.Any<RoutingHistoryEntry>(), Arg.Any<CancellationToken>()))
            .Do(callInfo => _recorded.Add(callInfo.ArgAt<RoutingHistoryEntry>(0)));
        UseGateways(_primary, _backup);
    }

    private void UseGateways(params GatewayConfiguration[] gateways) =>
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>()).Returns(gateways.ToList());

    private static GatewayConfiguration CreateGateway(
        string name,
        int priority,
        string modelId,
        string[] fallbackModelIds,
        params ModelMapping[] modelMappings) =>
        GatewayConfiguration.Create(
            name,
            AnthropicProviderTypes.Subscription,
            Priority.From(priority),
            modelId,
            EffortLevel.High,
            ultraMode: false,
            new Dictionary<string, string> { ["oauthAccessToken"] = "token" },
            fallbackModelIds: fallbackModelIds,
            modelMappings: modelMappings);

    private AnthropicMessagesRelay CreateSut() =>
        new(
            _repository,
            TestProviderTypePolicies.Create(null),
            _upstream,
            _historyStore,
            _usage,
            TestHealthTrackers.Create(_health, _repository, _events, _clock),
            _events,
            Options.Create(_options),
            Options.Create(new SessionsOptions()),
            _clock,
            NullLogger<AnthropicMessagesRelay>.Instance);

    private static MessagesRelayRequest Request(string? model, bool stream)
    {
        var body = new JsonObject
        {
            ["max_tokens"] = 1024,
            ["stream"] = stream,
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = "List the files" }),
        };
        if (model is not null)
            body["model"] = model;

        return new MessagesRelayRequest(body, new AnthropicClientHeaders("2023-06-01", []));
    }

    private Task RelayAsync(string? model, bool stream) =>
        CreateSut().RelayMessagesAsync(Request(model, stream), _sink);

    private void Answers(string gateway, string model, int status, string body = "{}") =>
        _upstream.ScriptModel(gateway, model, ScriptedUpstream.Status(status, body));

    private void Serves(string gateway, string model, bool stream) =>
        _upstream.ScriptModel(gateway, model, stream ? ScriptedUpstream.Stream(Sse.TextReply($"msg_{model}", 5, "ok")) : ScriptedUpstream.Status(200, "{}"));

    private RoutingHistoryEntry Entry => Assert.Single(_recorded);

    private GatewayHealth HealthOf(GatewayConfiguration gateway) => _health.Of(gateway.Id);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MatchingModel_IsServedByTheMappedModel_WithoutTheDefaultEffort(bool stream)
    {
        Serves("Primary", "small-1", stream);

        await RelayAsync(HaikuRequest, stream);

        Assert.Equal(["Primary/small-1"], _upstream.SentModels);
        Assert.False(_upstream.Requests[0].AddDefaultEffort);
        Assert.Equal("small-1", Entry.ModelUsed);
        Assert.StartsWith("Primary/small-1 x1 ", Assert.Single(_usage.Lines));
        Assert.Equal(["small-1"], Entry.Attempts.Select(attempt => attempt.ModelId));
        Assert.Equal(HaikuRequest, Assert.Single(_events.OfKind(RelayEventKinds.RequestStarted)).Model);
        Assert.Equal("small-1", Assert.Single(_events.OfKind(RelayEventKinds.RequestCompleted)).Model);
    }

    [Theory]
    [InlineData(OpusRequest, true)]
    [InlineData(OpusRequest, false)]
    [InlineData(null, true)]
    [InlineData(null, false)]
    public async Task NoMatchOrNoRequestedModel_UsesThePrimaryThenTheFallbacks_WithTheDefaultEffort(string? model, bool stream)
    {
        Answers("Primary", "model-a", 404);
        Serves("Primary", "model-b", stream);

        await RelayAsync(model, stream);

        Assert.Equal(["Primary/model-a", "Primary/model-b"], _upstream.SentModels);
        Assert.All(_upstream.Requests, request => Assert.True(request.AddDefaultEffort));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MappedModel404_FallsToThePrimary_WithoutCountingAgainstTheGateway(bool stream)
    {
        Answers("Primary", "small-1", 404);
        Serves("Primary", "model-a", stream);

        await RelayAsync(HaikuRequest, stream);

        Assert.Equal(["Primary/small-1", "Primary/model-a"], _upstream.SentModels);
        Assert.Equal([false, true], _upstream.Requests.Select(request => request.AddDefaultEffort));
        Assert.Equal("model-a", Entry.ModelUsed);
        Assert.Equal(0, HealthOf(_primary).ConsecutiveFailures);
        Assert.Null(HealthOf(_primary).LastFailureReason);
        var failed = Assert.Single(_events.OfKind(RelayEventKinds.AttemptFailed));
        Assert.Equal(("Primary", "small-1"), (failed.GatewayName, failed.Model));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FirstMatchingMappingWins(bool stream)
    {
        UseGateways(CreateGateway("Ordered", 1, "model-a", [], new("claude", "first"), new("haiku", "second")));
        Serves("Ordered", "first", stream);

        await RelayAsync(HaikuRequest, stream);

        Assert.Equal(["Ordered/first"], _upstream.SentModels);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MappedEqualToThePrimary_IsOneAttempt_AndCountsAsTheGatewaysLastModel(bool stream)
    {
        var same = CreateGateway("Same", 1, "model-a", [], new ModelMapping("haiku", "MODEL-A"));
        UseGateways(same, _backup);
        Answers("Same", "MODEL-A", 404);
        Serves("Backup", "small-2", stream);

        await RelayAsync(HaikuRequest, stream);

        Assert.Equal(["Same/MODEL-A", "Backup/small-2"], _upstream.SentModels);
        Assert.Equal(1, HealthOf(same).ConsecutiveFailures);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MappedEqualToAFallback_IsTriedFirst_AndNotAgain(bool stream)
    {
        UseGateways(CreateGateway("Same", 1, "model-a", ["model-b", "model-c"], new ModelMapping("haiku", "model-b")));
        Answers("Same", "model-b", 404);
        Answers("Same", "model-a", 404);
        Serves("Same", "model-c", stream);

        await RelayAsync(HaikuRequest, stream);

        Assert.Equal(["Same/model-b", "Same/model-a", "Same/model-c"], _upstream.SentModels);
    }

    // Backup has no fallbacks, but its mapping gives it two candidates, so its models are named.
    [Fact]
    public async Task NonStream_EverythingFailing_SummaryAndTimelineNameEveryModel()
    {
        Answers("Primary", "small-1", 401);
        Answers("Backup", "small-2", 404);
        Answers("Backup", "model-z", 500);

        await RelayAsync(HaikuRequest, stream: false);

        Assert.Contains("Primary (small-1): HTTP 401; Backup (small-2): HTTP 404; Backup (model-z): HTTP 500", _sink.Reply!.Body);
        Assert.Equal("Primary (small-1) -> Backup (small-2)", Assert.Single(_events.OfKind(RelayEventKinds.GatewaySwitched)).Detail);
    }

    [Fact]
    public async Task Stream_Takeover_AppliesTheSecondGatewaysOwnMapping()
    {
        _upstream.ScriptModel("Primary", "small-1", ScriptedUpstream.StreamThenDrop(Sse.MessageStart("msg_1"), Sse.TextStart(0), Sse.TextDelta(0, "Hello ")));
        _upstream.ScriptModel("Backup", "small-2", ScriptedUpstream.Stream(Sse.TextReply("msg_2", 5, "world")));

        await RelayAsync(HaikuRequest, stream: true);

        _sink.AssertWellFormed();
        Assert.Equal("Hello world", _sink.TextOf(0));
        Assert.Equal(["Primary/small-1", "Backup/small-2"], _upstream.SentModels);
        Assert.All(_upstream.Requests, request => Assert.False(request.AddDefaultEffort));
        var takeover = Assert.Single(_events.OfKind(RelayEventKinds.Takeover));
        Assert.Equal("small-2", takeover.Model);
        Assert.Contains("Primary (small-1)", takeover.Detail);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RetryRound_StillMatchesTheClientsModel(bool stream)
    {
        _options.RetryDelays = "2";
        UseGateways(_backup);
        var smallCalls = 0;
        var served = stream ? ScriptedUpstream.Stream(Sse.TextReply("msg_2", 5, "ok")) : ScriptedUpstream.Status(200, "{}");
        _upstream.ScriptModel("Backup", "small-2", cancellationToken =>
            ++smallCalls == 1 ? ScriptedUpstream.Status(529)(cancellationToken) : served(cancellationToken));
        Answers("Backup", "model-z", 529);

        await RelayAsync(HaikuRequest, stream);

        Assert.Equal(["Backup/small-2", "Backup/model-z", "Backup/small-2"], _upstream.SentModels);
    }

    [Fact]
    public async Task CountTokens_UsesTheMappedModel_ThenThePrimary()
    {
        Answers("Primary", "small-1", 404);
        Answers("Primary", "model-a", 200, """{"input_tokens":42}""");

        await CreateSut().RelayCountTokensAsync(Request(HaikuRequest, stream: false), _sink);

        Assert.Equal(200, _sink.Reply!.StatusCode);
        Assert.Equal(["Primary/small-1", "Primary/model-a"], _upstream.SentModels);
        Assert.All(_upstream.Requests, request => Assert.Equal(AnthropicMessagesEndpoint.CountTokens, request.Endpoint));
        Assert.Equal(0, HealthOf(_primary).ConsecutiveFailures);
    }
}
