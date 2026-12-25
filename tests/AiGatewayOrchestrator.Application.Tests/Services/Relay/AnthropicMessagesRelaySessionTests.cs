using System.Text.Json.Nodes;
using AiGatewayOrchestrator.Application.Configuration;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Application.Services.Relay;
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
/// What the relay records on the session timeline, how it reports gateway health, and the new
/// upstream session after repeated HTTP 502 answers. One pass over the gateways (no retry rounds).
/// </summary>
public sealed class AnthropicMessagesRelaySessionTests
{
    private const string ClientSession = "11111111-2222-3333-4444-555555555555";
    private const string Overloaded = """{"type":"error","error":{"type":"overloaded_error","message":"Overloaded"}}""";

    private readonly IGatewayConfigurationRepository _repository = Substitute.For<IGatewayConfigurationRepository>();
    private readonly IModelCatalogCache _catalogCache = Substitute.For<IModelCatalogCache>();
    private readonly ScriptedUpstream _upstream = new();
    private readonly InMemoryGatewayHealthRepository _health = new();
    private readonly ManualTimeProvider _clock = new(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));
    private readonly RecordingEventRecorder _events;
    private readonly MessagesRelayOptions _options = new() { FirstEventTimeoutSeconds = 5, StreamIdleTimeoutSeconds = 5, RetryDelays = "" };
    private readonly SessionsOptions _sessions = new();

    private readonly GatewayConfiguration _primary = Gateway("Primary", 1, AnthropicProviderTypes.Subscription);
    private readonly GatewayConfiguration _backup = Gateway("Backup", 2, AnthropicProviderTypes.Subscription);

    public AnthropicMessagesRelaySessionTests()
    {
        _events = new RecordingEventRecorder(_clock);
        UseGateways(_primary, _backup);
    }

    private static GatewayConfiguration Gateway(string name, int priority, string providerType) =>
        GatewayConfiguration.Create(
            name,
            providerType,
            Priority.From(priority),
            $"model-of-{name.ToLowerInvariant()}",
            EffortLevel.High,
            ultraMode: false,
            providerType == AnthropicProviderTypes.Subscription
                ? new Dictionary<string, string> { ["oauthAccessToken"] = "secret" }
                : new Dictionary<string, string> { ["apiKey"] = "secret", ["baseUrl"] = "https://gateway.example" });

    private void UseGateways(params GatewayConfiguration[] gateways)
    {
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>()).Returns(gateways.ToList());
        foreach (var gateway in gateways)
            _repository.GetByIdAsync(gateway.Id, Arg.Any<CancellationToken>()).Returns(gateway);
    }

    private AnthropicMessagesRelay CreateSut() =>
        new(
            _repository,
            TestProviderTypePolicies.Create(),
            _upstream,
            Substitute.For<IRoutingHistoryStore>(),
            new RecordingUsageRecorder(),
            TestHealthTrackers.Create(_health, _repository, _events, _clock, catalogCache: _catalogCache),
            _events,
            Options.Create(_options),
            Options.Create(_sessions),
            _clock,
            NullLogger<AnthropicMessagesRelay>.Instance);

    private static MessagesRelayRequest Request(bool stream = true, string? headerSession = null, string userId = $"user_abc_account_def_session_{ClientSession}") =>
        new(
            JsonNode.Parse($$"""
                {
                  "model": "claude-from-client",
                  "max_tokens": 1024,
                  "stream": {{(stream ? "true" : "false")}},
                  "metadata": { "user_id": "{{userId}}" },
                  "messages": [
                    { "role": "user", "content": "first question" },
                    { "role": "assistant", "content": "an answer" },
                    { "role": "user", "content": [
                      { "type": "text", "text": "Fix   the\nbuild please" },
                      { "type": "text", "text": "<system-reminder>internal</system-reminder>" }
                    ] }
                  ]
                }
                """)!.AsObject(),
            new AnthropicClientHeaders("2023-06-01", []))
        {
            ClientSessionId = headerSession,
        };

    private Task RelayAsync(MessagesRelayRequest? request = null) =>
        CreateSut().RelayMessagesAsync(request ?? Request(), new RecordingSink());

    [Fact]
    public async Task ServedCall_RecordsStartAndCompletion_UnderTheMetadataSession()
    {
        _upstream.Streams("Primary", Sse.TextReply("msg_1", 7, "Done"));

        await RelayAsync();

        Assert.Equal([RelayEventKinds.RequestStarted, RelayEventKinds.RequestCompleted], _events.Kinds);
        var started = _events.Events[0];
        var completed = _events.Events[1];
        Assert.All(_events.Events, relayEvent => Assert.Equal(ClientSession, relayEvent.SessionKey));
        Assert.Equal(started.RequestId, completed.RequestId);
        Assert.Equal("claude-from-client", started.Model);
        Assert.Equal("Fix the build please", started.PromptPreview);
        Assert.Equal("streamed", started.Detail);
        Assert.Equal("Primary", completed.GatewayName);
        Assert.Equal("model-of-primary", completed.Model);
        Assert.Equal((25, 7), (completed.InputTokens, completed.OutputTokens));
        Assert.StartsWith("stop_reason end_turn after", completed.Detail);
    }

    [Fact]
    public async Task SessionHeader_WinsOverTheMetadataSession()
    {
        _upstream.Streams("Primary", Sse.TextReply("msg_1", 1, "ok"));

        await RelayAsync(Request(headerSession: "header-session-id"));

        Assert.All(_events.Events, relayEvent => Assert.Equal("header-session-id", relayEvent.SessionKey));
    }

    [Fact]
    public async Task NoSessionIdAnywhere_RecordsUnderUnknown()
    {
        _upstream.Streams("Primary", Sse.TextReply("msg_1", 1, "ok"));

        await RelayAsync(Request(userId: "user_without_session"));

        Assert.All(_events.Events, relayEvent => Assert.Equal(SessionKeys.Unknown, relayEvent.SessionKey));
    }

    [Fact]
    public async Task PromptPreviewSwitchedOff_IsNotStored()
    {
        _sessions.StorePromptPreview = false;
        _upstream.Streams("Primary", Sse.TextReply("msg_1", 1, "ok"));

        await RelayAsync();

        Assert.All(_events.Events, relayEvent => Assert.Null(relayEvent.PromptPreview));
    }

    [Fact]
    public async Task Failover_RecordsTheFailedAttemptAndTheSwitch()
    {
        _upstream.Answers("Primary", 529, Overloaded);
        _upstream.Streams("Backup", Sse.TextReply("msg_b", 2, "ok"));

        await RelayAsync();

        Assert.Equal(
            [RelayEventKinds.RequestStarted, RelayEventKinds.AttemptFailed, RelayEventKinds.GatewaySwitched, RelayEventKinds.RequestCompleted],
            _events.Kinds);
        Assert.Equal(("Primary", "HTTP 529"), (_events.Events[1].GatewayName, _events.Events[1].Detail));
        Assert.Equal(("Backup", "Primary -> Backup"), (_events.Events[2].GatewayName, _events.Events[2].Detail));
    }

    [Fact]
    public async Task MidStreamFailure_RecordsATakeover()
    {
        _upstream.StreamsThenDrops("Primary", Sse.MessageStart("msg_p"), Sse.TextStart(0), Sse.TextDelta(0, "Hel"), Sse.BlockStop(0));
        _upstream.Streams("Backup", Sse.TextReply("msg_b", 3, "lo"));

        await RelayAsync();

        var takeover = Assert.Single(_events.OfKind(RelayEventKinds.Takeover));
        Assert.Equal("Backup", takeover.GatewayName);
        Assert.Equal("Continues the reply Primary broke off after 1 content block.", takeover.Detail);
        Assert.Empty(_events.OfKind(RelayEventKinds.GatewaySwitched));
    }

    [Fact]
    public async Task EveryGatewayFails_RecordsRequestFailedWithTheSummary()
    {
        _upstream.Answers("Primary", 529, Overloaded);
        _upstream.Answers("Backup", 500, Overloaded);

        await RelayAsync();

        var failed = Assert.Single(_events.OfKind(RelayEventKinds.RequestFailed));
        Assert.Equal("All Anthropic gateways failed: Primary: HTTP 529; Backup: HTTP 500", failed.Detail);
    }

    [Fact]
    public async Task TenFailures_MarkTheGatewayDown_AndTheNextCallSkipsIt()
    {
        _upstream.Answers("Primary", 529, Overloaded);
        _upstream.Streams("Backup", Sse.TextReply("msg_b", 1, "ok"));

        for (var call = 0; call < 10; call++)
            await RelayAsync();
        await RelayAsync();

        Assert.Equal(10, _upstream.RequestsTo("Primary").Count());
        var down = Assert.Single(_events.OfKind(RelayEventKinds.GatewayDown));
        Assert.Equal("Primary", down.GatewayName);
        Assert.Equal(ClientSession, down.SessionKey);
        Assert.Equal("Marked down until 12:01:00 UTC (trip 1 of 3) after 10 consecutive failures: HTTP 529", down.Detail);
    }

    [Fact]
    public async Task RejectedRequests_DoNotCountAgainstTheGateway()
    {
        _upstream.Answers("Primary", 400, """{"type":"error","error":{"type":"invalid_request_error","message":"bad"}}""");

        for (var call = 0; call < 12; call++)
            await RelayAsync();

        Assert.Equal(12, _upstream.RequestsTo("Primary").Count());
        Assert.Equal(0, _health.Of(_primary.Id).ConsecutiveFailures);
    }

    [Fact]
    public async Task SuccessOnTrial_RecordsGatewayUp()
    {
        _health.Put(GatewayHealth.Rehydrate(_primary.Id, 0, 1, _clock.GetUtcNow().AddSeconds(-1), _clock.GetUtcNow().AddMinutes(-1), null, "HTTP 529", null, 0, 0));
        _upstream.Streams("Primary", Sse.TextReply("msg_1", 1, "ok"));

        await RelayAsync();

        Assert.Single(_events.OfKind(RelayEventKinds.GatewayUp));
        Assert.Equal(GatewayHealthState.Up, _health.Of(_primary.Id).StateAt(_clock.GetUtcNow()));
    }

    [Fact]
    public async Task StreamBreakingAfterAToolCall_StillCountsAsAGatewayFailure()
    {
        _upstream.StreamsThenDrops(
            "Primary",
            Sse.MessageStart("msg_p"), Sse.ToolUseStart(0, "toolu_1"), Sse.InputJsonDelta(0, """{"command":"ls"}"""), Sse.BlockStop(0));

        await RelayAsync();

        Assert.Equal(1, _health.Of(_primary.Id).ConsecutiveFailures);
        Assert.Single(_events.OfKind(RelayEventKinds.RequestCompleted));
    }

    [Fact]
    public async Task Three502s_OnAnApiKeyGateway_StartANewUpstreamSession_WithARewrittenSessionId()
    {
        var apiKeyGateway = Gateway("Keyed", 1, AnthropicProviderTypes.ApiKey);
        UseGateways(apiKeyGateway, _backup);
        _upstream.InTurn("Keyed", ScriptedUpstream.Status(502), ScriptedUpstream.Status(502), ScriptedUpstream.Status(502), ScriptedUpstream.Stream(Sse.TextReply("msg_k", 1, "ok")));
        _upstream.Streams("Backup", Sse.TextReply("msg_b", 1, "ok"));

        for (var call = 0; call < 4; call++)
            await RelayAsync();

        var newSession = Assert.Single(_events.OfKind(RelayEventKinds.NewSession));
        Assert.Equal("Keyed", newSession.GatewayName);
        var requests = _upstream.RequestsTo("Keyed").ToList();
        Assert.Equal([0, 0, 0, 1], requests.Select(request => request.SessionGeneration));
        Assert.Equal($"user_abc_account_def_session_{ClientSession}", UserIdOf(requests[0].Body));
        var upstreamSession = ClaudeCodeSession.UpstreamSessionId(ClientSession, apiKeyGateway.Id, 1);
        Assert.Equal($"user_abc_account_def_session_{upstreamSession}", UserIdOf(requests[3].Body));
        Assert.All(_upstream.RequestsTo("Backup"), request => Assert.Equal($"user_abc_account_def_session_{ClientSession}", UserIdOf(request.Body)));
    }

    [Fact]
    public async Task Three502s_OnASubscriptionGateway_UseNewConnectionsButLeaveTheBodyUntouched()
    {
        _upstream.InTurn("Primary", ScriptedUpstream.Status(502), ScriptedUpstream.Status(502), ScriptedUpstream.Status(502), ScriptedUpstream.Stream(Sse.TextReply("msg_p", 1, "ok")));
        _upstream.Streams("Backup", Sse.TextReply("msg_b", 1, "ok"));

        for (var call = 0; call < 4; call++)
            await RelayAsync();

        var last = _upstream.RequestsTo("Primary").Last();
        Assert.Equal(1, last.SessionGeneration);
        Assert.Equal($"user_abc_account_def_session_{ClientSession}", UserIdOf(last.Body));
    }

    [Fact]
    public async Task CountTokens_RecordsNoRequestEvents()
    {
        _upstream.Answers("Primary", 200, """{"input_tokens":42}""");

        await CreateSut().RelayCountTokensAsync(Request(stream: false), new RecordingSink());

        Assert.Empty(_events.Events);
    }

    private static string? UserIdOf(JsonObject body) => (string?)body["metadata"]?["user_id"];
}
