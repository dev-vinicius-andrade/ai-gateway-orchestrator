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

public sealed class AnthropicMessagesRelayTests
{
    private const string Secret = "oauth-very-secret-token";
    private const string ContinueInstruction =
        "Your previous reply was cut off by a connection failure right after the content above. " +
        "Continue exactly where it stopped. Do not repeat anything already written and do not mention the interruption.";

    private readonly IGatewayConfigurationRepository _repository = Substitute.For<IGatewayConfigurationRepository>();
    private readonly IRoutingHistoryStore _historyStore = Substitute.For<IRoutingHistoryStore>();
    private readonly ScriptedUpstream _upstream = new();
    private readonly RecordingSink _sink = new();
    private readonly List<RoutingHistoryEntry> _recorded = [];
    // No retry rounds: these tests cover one pass over the gateways (the retry loop has its own tests).
    private readonly MessagesRelayOptions _options = new() { FirstEventTimeoutSeconds = 5, StreamIdleTimeoutSeconds = 5, RetryDelays = "" };
    private readonly InMemoryGatewayHealthRepository _health = new();
    private readonly RecordingEventRecorder _events = new();

    private readonly GatewayConfiguration _primary = CreateGateway("Primary", 1, "claude-opus-5-5");
    private readonly GatewayConfiguration _backup = CreateGateway("Backup", 2, "claude-sonnet-5-5");

    public AnthropicMessagesRelayTests()
    {
        _historyStore
            .When(store => store.AddAsync(Arg.Any<RoutingHistoryEntry>(), Arg.Any<CancellationToken>()))
            .Do(callInfo => _recorded.Add(callInfo.ArgAt<RoutingHistoryEntry>(0)));
        UseGateways(_primary, _backup);
    }

    private string? _enabledProviderTypes;

    private AnthropicMessagesRelay CreateSut() =>
        new(
            _repository,
            TestProviderTypePolicies.Create(_enabledProviderTypes),
            _upstream,
            _historyStore,
            new RecordingUsageRecorder(),
            TestHealthTrackers.Create(_health, _repository, _events, TimeProvider.System),
            _events,
            Options.Create(_options),
            Options.Create(new SessionsOptions()),
            TimeProvider.System,
            NullLogger<AnthropicMessagesRelay>.Instance);

    private static GatewayConfiguration CreateGateway(string name, int priority, string modelId, string providerType = AnthropicProviderTypes.Subscription) =>
        GatewayConfiguration.Create(
            name,
            providerType,
            Priority.From(priority),
            modelId,
            EffortLevel.High,
            ultraMode: false,
            new Dictionary<string, string> { ["oauthAccessToken"] = Secret });

    private void UseGateways(params GatewayConfiguration[] gateways) =>
        _repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>()).Returns(gateways.ToList());

    private static JsonObject OriginalBody(bool stream = true) =>
        JsonNode.Parse($$"""
            {
              "model": "claude-from-client",
              "max_tokens": 1024,
              "stream": {{(stream ? "true" : "false")}},
              "tools": [{ "name": "Bash", "input_schema": { "type": "object" } }],
              "messages": [{ "role": "user", "content": [{ "type": "text", "text": "List the files" }] }]
            }
            """)!.AsObject();

    private static MessagesRelayRequest Request(JsonObject? body = null) =>
        new(body ?? OriginalBody(), new AnthropicClientHeaders("2023-06-01", ["claude-code-20250219"]));

    private Task RelayAsync(MessagesRelayRequest? request = null, CancellationToken cancellationToken = default) =>
        CreateSut().RelayMessagesAsync(request ?? Request(), _sink, cancellationToken);

    private static void AssertSameJson(JsonNode expected, JsonNode actual) =>
        Assert.True(JsonNode.DeepEquals(expected, actual), $"expected {expected.ToJsonString()}\nactual   {actual.ToJsonString()}");

    private RoutingHistoryEntry SingleHistoryEntry() => Assert.Single(_recorded);

    // ---- streaming: happy path ---------------------------------------------------------

    [Fact]
    public async Task Stream_HappyPath_PassesEventsThroughAndRecordsServedHistory()
    {
        _upstream.Streams("Primary",
        [
            Sse.MessageStart("msg_1"),
            Sse.Ping(),
            Sse.TextStart(0),
            Sse.TextDelta(0, "Hello"),
            Sse.TextDelta(0, " world"),
            Sse.BlockStop(0),
            Sse.MessageDelta("end_turn", 12),
            Sse.MessageStop(),
        ]);

        await RelayAsync();

        Assert.Equal(
            ["message_start", "ping", "content_block_start", "content_block_delta", "content_block_delta", "content_block_stop", "message_delta", "message_stop"],
            _sink.EventNames);
        _sink.AssertWellFormed();
        Assert.Equal("Hello world", _sink.TextOf(0));
        Assert.Equal("end_turn", (string?)RecordingSink.Data(_sink.Events[^2])["delta"]!["stop_reason"]);

        var request = Assert.Single(_upstream.Requests);
        Assert.True(request.Stream);
        AssertSameJson(OriginalBody(), request.Body);

        var entry = SingleHistoryEntry();
        Assert.Equal(RoutingOutcome.Succeeded, entry.Outcome);
        Assert.Equal("Primary", entry.ServedByGatewayName);
        Assert.Equal("claude-opus-5-5", entry.ModelUsed);
        Assert.Equal(12, entry.TokensUsed);
        Assert.True(Assert.Single(entry.Attempts).Succeeded);
    }

    [Fact]
    public async Task Stream_RenumbersUpstreamIndexesToConsecutiveClientIndexes()
    {
        _upstream.Streams("Primary",
        [
            Sse.MessageStart(),
            Sse.TextStart(3),
            Sse.TextDelta(3, "Running it."),
            Sse.BlockStop(3),
            Sse.ToolUseStart(7, "toolu_1"),
            Sse.InputJsonDelta(7, "{\"command\":\"ls\"}"),
            Sse.BlockStop(7),
            Sse.MessageDelta("tool_use", 20),
            Sse.MessageStop(),
        ]);

        await RelayAsync();

        _sink.AssertWellFormed();
        Assert.Equal(
            [("content_block_start", 0), ("content_block_delta", 0), ("content_block_stop", 0),
             ("content_block_start", 1), ("content_block_delta", 1), ("content_block_stop", 1)],
            _sink.BlockEvents());
    }

    // ---- streaming: failover before anything was sent -----------------------------------

    [Fact]
    public async Task Stream_GatewayStatusFailureBeforeMessageStart_RetriesNextGatewayWithOriginalBody()
    {
        _upstream.Answers("Primary", 529, """{"type":"error","error":{"type":"overloaded_error","message":"Overloaded"}}""");
        _upstream.Streams("Backup", Sse.TextReply("msg_backup", 5, "Hi"));

        await RelayAsync();

        _sink.AssertWellFormed();
        Assert.Equal("msg_backup", (string?)RecordingSink.Data(_sink.Events[0])["message"]!["id"]);
        AssertSameJson(OriginalBody(), _upstream.RequestsTo("Backup").Single().Body);

        var entry = SingleHistoryEntry();
        Assert.Equal("Backup", entry.ServedByGatewayName);
        Assert.Equal("claude-sonnet-5-5", entry.ModelUsed);
        Assert.Equal(["HTTP 529", null], entry.Attempts.Select(attempt => attempt.FailureMessage));
    }

    [Fact]
    public async Task Stream_ConnectionDropBeforeMessageStart_IsPlainFailover()
    {
        _upstream.StreamsThenDrops("Primary");
        _upstream.Streams("Backup", Sse.TextReply("msg_backup", 5, "Hi"));

        await RelayAsync();

        _sink.AssertWellFormed();
        AssertSameJson(OriginalBody(), _upstream.RequestsTo("Backup").Single().Body);
        Assert.Equal("connection lost (IOException)", SingleHistoryEntry().Attempts[0].FailureMessage);
    }

    [Fact]
    public async Task Stream_FirstEventTimeout_FailsOverToNextGateway()
    {
        _options.FirstEventTimeoutSeconds = 1;
        _upstream.NeverAnswers("Primary");
        _upstream.Streams("Backup", Sse.TextReply("msg_backup", 5, "Hi"));

        await RelayAsync();

        _sink.AssertWellFormed();
        Assert.Equal(["timed out", null], SingleHistoryEntry().Attempts.Select(attempt => attempt.FailureMessage));
    }

    [Theory]
    [InlineData(400)]
    [InlineData(413)]
    public async Task Stream_RequestRejectedAs400Or413_IsReturnedVerbatimWithoutFailover(int status)
    {
        const string body = """{"type":"error","error":{"type":"invalid_request_error","message":"messages: bad"}}""";
        _upstream.Answers("Primary", status, body);

        await RelayAsync();

        Assert.Equal(new RelayReply(status, body, "application/json"), _sink.Reply);
        Assert.Empty(_upstream.RequestsTo("Backup"));
        var entry = SingleHistoryEntry();
        Assert.Equal(RoutingOutcome.Failed, entry.Outcome);
        Assert.Equal($"HTTP {status}", Assert.Single(entry.Attempts).FailureMessage);
    }

    [Fact]
    public async Task Stream_AllGatewaysFailBeforeCommit_Replies529OverloadedListingGateways()
    {
        _upstream.Answers("Primary", 503, "{}");
        _upstream.Throws("Backup", new InvalidOperationException($"boom {Secret}"));

        await RelayAsync();

        var reply = Assert.IsType<RelayReply>(_sink.Reply);
        Assert.Equal(529, reply.StatusCode);
        var error = JsonNode.Parse(reply.Body)!;
        Assert.Equal("error", (string?)error["type"]);
        Assert.Equal("overloaded_error", (string?)error["error"]!["type"]);
        var message = (string)error["error"]!["message"]!;
        Assert.Contains("Primary: HTTP 503", message);
        Assert.Contains("Backup: unexpected error (InvalidOperationException)", message);
        Assert.DoesNotContain(Secret, message);
        Assert.Equal(RoutingOutcome.Failed, SingleHistoryEntry().Outcome);
    }

    // ---- streaming: mid-stream takeover -------------------------------------------------

    [Fact]
    public async Task Stream_DropMidText_SendsExactContinuationBodyAndMergesIntoOpenTextBlock()
    {
        _upstream.StreamsThenDrops("Primary",
        [
            Sse.MessageStart("msg_primary"),
            Sse.TextStart(0),
            Sse.TextDelta(0, "Hello "),
            Sse.TextDelta(0, "world \n"),
        ]);
        _upstream.Streams("Backup", Sse.TextReply("msg_backup", 9, " and the rest."));

        await RelayAsync();

        var expectedBody = OriginalBody();
        expectedBody["messages"]!.AsArray().Add(JsonNode.Parse("""{"role":"assistant","content":[{"type":"text","text":"Hello world"}]}"""));
        expectedBody["messages"]!.AsArray().Add(new JsonObject
        {
            ["role"] = "user",
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = ContinueInstruction }),
        });
        AssertSameJson(expectedBody, _upstream.RequestsTo("Backup").Single().Body);

        _sink.AssertWellFormed();
        Assert.Equal("msg_primary", (string?)RecordingSink.Data(_sink.Events[0])["message"]!["id"]);
        Assert.Equal(1, _sink.BlockEvents().Count(block => block.Event == "content_block_start"));
        Assert.Equal("Hello world \n and the rest.", _sink.TextOf(0));

        var entry = SingleHistoryEntry();
        Assert.Equal("Backup", entry.ServedByGatewayName);
        Assert.Equal(
            ["stream interrupted after 1 content blocks: connection lost (IOException)", null],
            entry.Attempts.Select(attempt => attempt.FailureMessage));
    }

    [Fact]
    public async Task Stream_DropAfterMessageDelta_FinishesLocallyWithoutTakeover()
    {
        _upstream.StreamsThenDrops("Primary",
        [
            Sse.MessageStart(),
            Sse.TextStart(0),
            Sse.TextDelta(0, "Complete answer."),
            Sse.BlockStop(0),
            Sse.MessageDelta("max_tokens", 5),
        ]);
        _upstream.Streams("Backup", Sse.TextReply("msg_backup", 7, "Duplicate."));

        await RelayAsync();

        _sink.AssertWellFormed();
        Assert.Empty(_upstream.RequestsTo("Backup"));
        Assert.Equal(["message_delta", "message_stop"], _sink.EventNames.TakeLast(2));
        Assert.Equal("max_tokens", (string?)RecordingSink.Data(_sink.Events[^2])["delta"]!["stop_reason"]);
        Assert.Equal("Complete answer.", _sink.TextOf(0));
        Assert.DoesNotContain(_sink.Events, sseEvent => sseEvent.Data.Contains("Duplicate", StringComparison.Ordinal));

        var entry = SingleHistoryEntry();
        Assert.Equal(RoutingOutcome.Succeeded, entry.Outcome);
        Assert.Equal("Primary", entry.ServedByGatewayName);
        Assert.Equal(5, entry.TokensUsed);
        Assert.Equal(
            "stream interrupted after message_delta: connection lost (IOException)",
            Assert.Single(entry.Attempts).FailureMessage);
    }

    [Fact]
    public async Task Stream_EndedAfterMessageDeltaWithOpenText_ClosesTextAndFinishesLocally()
    {
        _upstream.Streams("Primary",
        [
            Sse.MessageStart(),
            Sse.TextStart(0),
            Sse.TextDelta(0, "Done"),
            Sse.MessageDelta("end_turn", 3),
        ]);

        await RelayAsync();

        _sink.AssertWellFormed();
        Assert.Empty(_upstream.RequestsTo("Backup"));
        Assert.Equal(["content_block_stop", "message_delta", "message_stop"], _sink.EventNames.TakeLast(3));
        Assert.Equal(
            "stream interrupted after message_delta: stream ended before message_stop",
            Assert.Single(SingleHistoryEntry().Attempts).FailureMessage);
    }

    [Fact]
    public async Task Stream_DropBeforeMessageDeltaOnContinuation_StillSumsTokensAcrossGateways()
    {
        _upstream.StreamsThenDrops("Primary", [Sse.MessageStart(), Sse.TextStart(0), Sse.TextDelta(0, "Half")]);
        _upstream.Streams("Backup", Sse.TextReply("msg_backup", 7, " done."));

        await RelayAsync();

        _sink.AssertWellFormed();
        Assert.Equal(7, SingleHistoryEntry().TokensUsed);
        Assert.Equal("Half done.", _sink.TextOf(0));
    }

    [Fact]
    public async Task Stream_DropWhileToolUseIsBuffered_NeverDeliversTheBufferedBlock()
    {
        _upstream.StreamsThenDrops("Primary",
        [
            Sse.MessageStart(),
            Sse.TextStart(0),
            Sse.TextDelta(0, "Let me check."),
            Sse.BlockStop(0),
            Sse.ToolUseStart(1, "toolu_half"),
            Sse.InputJsonDelta(1, "{\"comm"),
        ]);
        _upstream.Streams("Backup",
        [
            Sse.MessageStart("msg_backup"),
            Sse.ToolUseStart(0, "toolu_whole"),
            Sse.InputJsonDelta(0, "{\"command\":\"ls\"}"),
            Sse.BlockStop(0),
            Sse.MessageDelta("tool_use", 8),
            Sse.MessageStop(),
        ]);

        await RelayAsync();

        _sink.AssertWellFormed();
        Assert.DoesNotContain(_sink.Events, sseEvent => sseEvent.Data.Contains("toolu_half", StringComparison.Ordinal));
        var toolStart = Assert.Single(_sink.Events, sseEvent => sseEvent.Data.Contains("toolu_whole", StringComparison.Ordinal));
        Assert.Equal(1, RecordingSink.Data(toolStart)["index"]!.GetValue<int>());

        var continuation = _upstream.RequestsTo("Backup").Single().Body["messages"]!.AsArray();
        AssertSameJson(
            JsonNode.Parse("""{"role":"assistant","content":[{"type":"text","text":"Let me check."}]}""")!,
            continuation[^2]!);
    }

    [Fact]
    public async Task Stream_DropWhileThinkingIsBuffered_DropsItAndRetriesWithOriginalBody()
    {
        _upstream.StreamsThenDrops("Primary",
        [
            Sse.MessageStart(),
            Sse.ThinkingStart(0),
            Sse.ThinkingDelta(0, "Considering the half-written idea"),
        ]);
        _upstream.Streams("Backup", Sse.TextReply("msg_backup", 4, "Answer."));

        await RelayAsync();

        _sink.AssertWellFormed();
        Assert.DoesNotContain(_sink.Events, sseEvent => sseEvent.Data.Contains("thinking", StringComparison.Ordinal));
        AssertSameJson(OriginalBody(), _upstream.RequestsTo("Backup").Single().Body);
        Assert.Equal("Answer.", _sink.TextOf(0));
    }

    [Fact]
    public async Task Stream_DropAfterToolUseWasDelivered_FinishesWithToolUseStopReasonWithoutFailover()
    {
        _upstream.StreamsThenDrops("Primary",
        [
            Sse.MessageStart(),
            Sse.TextStart(0),
            Sse.TextDelta(0, "Running"),
            Sse.BlockStop(0),
            Sse.ToolUseStart(1, "toolu_1"),
            Sse.InputJsonDelta(1, "{\"command\":\"ls\"}"),
            Sse.BlockStop(1),
            Sse.TextStart(2),
            Sse.TextDelta(2, "while"),
        ]);

        await RelayAsync();

        _sink.AssertWellFormed();
        Assert.Empty(_upstream.RequestsTo("Backup"));
        var messageDelta = RecordingSink.Data(_sink.Events[^2]);
        Assert.Equal("message_delta", (string?)messageDelta["type"]);
        Assert.Equal("tool_use", (string?)messageDelta["delta"]!["stop_reason"]);
        Assert.Equal("while", _sink.TextOf(2));

        var entry = SingleHistoryEntry();
        Assert.Equal(RoutingOutcome.Succeeded, entry.Outcome);
        Assert.Equal("Primary", entry.ServedByGatewayName);
        Assert.Equal(
            "stream interrupted after 3 content blocks: connection lost (IOException)",
            Assert.Single(entry.Attempts).FailureMessage);
    }

    [Fact]
    public async Task Stream_ContinuationStartingWithThinking_ClosesOpenTextBlockFirst()
    {
        _upstream.StreamsThenDrops("Primary",
        [
            Sse.MessageStart(),
            Sse.TextStart(0),
            Sse.TextDelta(0, "Partial"),
        ]);
        _upstream.Streams("Backup",
        [
            Sse.MessageStart("msg_backup"),
            Sse.ThinkingStart(0),
            Sse.ThinkingDelta(0, "Where was I?"),
            Sse.SignatureDelta(0, "sig-123"),
            Sse.BlockStop(0),
            Sse.TextStart(1),
            Sse.TextDelta(1, " answer"),
            Sse.BlockStop(1),
            Sse.MessageDelta("end_turn", 6),
            Sse.MessageStop(),
        ]);

        await RelayAsync();

        _sink.AssertWellFormed();
        Assert.Equal(
            [("content_block_start", 0), ("content_block_delta", 0), ("content_block_stop", 0),
             ("content_block_start", 1), ("content_block_delta", 1), ("content_block_delta", 1), ("content_block_stop", 1),
             ("content_block_start", 2), ("content_block_delta", 2), ("content_block_stop", 2)],
            _sink.BlockEvents());
        Assert.Equal("Partial", _sink.TextOf(0));
        Assert.Equal(" answer", _sink.TextOf(2));
    }

    [Fact]
    public async Task Stream_SecondInterruption_ContinuationCarriesEveryDeliveredBlock()
    {
        var third = CreateGateway("Third", 3, "claude-haiku-5-5");
        UseGateways(_primary, _backup, third);
        _upstream.StreamsThenDrops("Primary", [Sse.MessageStart(), Sse.TextStart(0), Sse.TextDelta(0, "One")]);
        _upstream.StreamsThenDrops("Backup",
        [
            Sse.MessageStart(),
            Sse.TextStart(0),
            Sse.TextDelta(0, " two"),
            Sse.BlockStop(0),
            Sse.ThinkingStart(1),
            Sse.ThinkingDelta(1, "hmm"),
            Sse.SignatureDelta(1, "sig-1"),
            Sse.BlockStop(1),
        ]);
        _upstream.Streams("Third", Sse.TextReply("msg_third", 3, "Three."));

        await RelayAsync();

        _sink.AssertWellFormed();
        var assistant = _upstream.RequestsTo("Third").Single().Body["messages"]!.AsArray()[^2]!;
        AssertSameJson(
            JsonNode.Parse("""
                {"role":"assistant","content":[
                  {"type":"text","text":"One two"},
                  {"type":"thinking","thinking":"hmm","signature":"sig-1"}
                ]}
                """)!,
            assistant);
        Assert.Equal(3, SingleHistoryEntry().Attempts.Count);
    }

    [Fact]
    public async Task Stream_UpstreamErrorEventMidStream_IsTakenOver()
    {
        _upstream.Streams("Primary", [Sse.MessageStart(), Sse.TextStart(0), Sse.TextDelta(0, "Hel"), Sse.Error("overloaded_error")]);
        _upstream.Streams("Backup", Sse.TextReply("msg_backup", 2, "lo"));

        await RelayAsync();

        _sink.AssertWellFormed();
        Assert.Equal("Hello", _sink.TextOf(0));
        Assert.Equal(
            "stream interrupted after 1 content blocks: upstream error event (overloaded_error)",
            SingleHistoryEntry().Attempts[0].FailureMessage);
    }

    [Fact]
    public async Task Stream_EndedWithoutMessageStop_IsTakenOver()
    {
        _upstream.Streams("Primary", [Sse.MessageStart(), Sse.TextStart(0), Sse.TextDelta(0, "Hel")]);
        _upstream.Streams("Backup", Sse.TextReply("msg_backup", 2, "lo"));

        await RelayAsync();

        _sink.AssertWellFormed();
        Assert.Equal("Hello", _sink.TextOf(0));
        Assert.EndsWith("stream ended before message_stop", SingleHistoryEntry().Attempts[0].FailureMessage);
    }

    [Fact]
    public async Task Stream_IdleTimeout_CountsAsInterruption()
    {
        _options.StreamIdleTimeoutSeconds = 1;
        _upstream.StreamsThenHangs("Primary", [Sse.MessageStart(), Sse.TextStart(0), Sse.TextDelta(0, "Slow")]);
        _upstream.Streams("Backup", Sse.TextReply("msg_backup", 2, " but done"));

        await RelayAsync();

        _sink.AssertWellFormed();
        Assert.Equal("Slow but done", _sink.TextOf(0));
        Assert.Equal(
            ["stream interrupted after 1 content blocks: timed out", null],
            SingleHistoryEntry().Attempts.Select(attempt => attempt.FailureMessage));
    }

    [Fact]
    public async Task Stream_AllGatewaysFailAfterCommit_ClosesOpenTextAndEndsWithErrorEvent()
    {
        _upstream.StreamsThenDrops("Primary", [Sse.MessageStart(), Sse.TextStart(0), Sse.TextDelta(0, "abc")]);
        _upstream.Answers("Backup", 529, "{}");

        await RelayAsync();

        _sink.AssertWellFormed(endsWithError: true);
        Assert.Equal("content_block_stop", _sink.Events[^2].Event);
        var error = RecordingSink.Data(_sink.Events[^1]);
        Assert.Equal("overloaded_error", (string?)error["error"]!["type"]);
        Assert.Contains("Primary: stream interrupted after 1 content blocks", (string?)error["error"]!["message"]);
        Assert.Contains("Backup: stream interrupted after 1 content blocks: HTTP 529", (string?)error["error"]!["message"]);
        Assert.Equal(RoutingOutcome.Failed, SingleHistoryEntry().Outcome);
    }

    [Fact]
    public async Task Stream_ClientCancels_NoFailoverAndNoHistory()
    {
        using var client = new CancellationTokenSource();
        _upstream.StreamsThenHangs("Primary", [Sse.MessageStart(), Sse.TextStart(0), Sse.TextDelta(0, "abc")]);
        _upstream.Streams("Backup", Sse.TextReply("msg_backup", 2, "never"));
        _sink.AfterWrite = sseEvent =>
        {
            if (sseEvent.Event == "content_block_delta")
                client.Cancel();
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RelayAsync(cancellationToken: client.Token));

        Assert.Empty(_upstream.RequestsTo("Backup"));
        Assert.Empty(_recorded);
    }

    // ---- gateway selection ------------------------------------------------------------

    [Fact]
    public async Task NoGatewaysConfigured_Replies503ApiErrorWithoutHistory()
    {
        UseGateways();

        await RelayAsync();

        AssertAnthropicError(503, "api_error");
        Assert.Empty(_upstream.Requests);
        Assert.Empty(_recorded);
    }

    [Fact]
    public async Task OnlyNonAnthropicGateways_Replies503ApiError()
    {
        UseGateways(CreateGateway("OpenAI", 1, "gpt-4o", providerType: "api-key"));

        await RelayAsync();

        AssertAnthropicError(503, "api_error");
        Assert.Empty(_upstream.Requests);
    }

    [Fact]
    public async Task NonAnthropicGateways_AreSkippedAndNotRecordedAsAttempts()
    {
        UseGateways(CreateGateway("OpenAI", 1, "gpt-4o", providerType: "api-key"), _backup);
        _upstream.Streams("Backup", Sse.TextReply("msg_backup", 2, "Hi"));

        await RelayAsync();

        _sink.AssertWellFormed();
        var attempt = Assert.Single(SingleHistoryEntry().Attempts);
        Assert.Equal("Backup", attempt.GatewayName);
        Assert.Equal(1, attempt.Order);
    }

    [Fact]
    public async Task TurnedOffGateway_IsSkippedAndNotRecordedAsAttempt()
    {
        _primary.Disable();
        _upstream.Streams("Backup", Sse.TextReply("msg_backup", 2, "Hi"));

        await RelayAsync();

        _sink.AssertWellFormed();
        Assert.Empty(_upstream.RequestsTo("Primary"));
        var attempt = Assert.Single(SingleHistoryEntry().Attempts);
        Assert.Equal("Backup", attempt.GatewayName);
        Assert.Equal(1, attempt.Order);
    }

    [Fact]
    public async Task GatewayOfDisabledProviderType_IsSkipped()
    {
        _enabledProviderTypes = AnthropicProviderTypes.ApiKey;
        var company = CreateGateway("Company", 3, "claude-opus-5-5", providerType: AnthropicProviderTypes.ApiKey);
        UseGateways(_primary, _backup, company);
        _upstream.Streams("Company", Sse.TextReply("msg_company", 2, "Hi"));

        await RelayAsync();

        _sink.AssertWellFormed();
        Assert.Empty(_upstream.RequestsTo("Primary"));
        Assert.Empty(_upstream.RequestsTo("Backup"));
        Assert.Equal(["Company"], SingleHistoryEntry().Attempts.Select(a => a.GatewayName));
    }

    [Fact]
    public async Task NoActiveAnthropicGateway_Replies503ApiErrorNamingTheDisabledGateways()
    {
        _enabledProviderTypes = "api-key";
        _primary.Disable();
        UseGateways(_primary, _backup, CreateGateway("OpenAI", 3, "gpt-4o", providerType: "api-key"));

        await RelayAsync();

        AssertAnthropicError(503, "api_error");
        var message = (string)JsonNode.Parse(_sink.Reply!.Body)!["error"]!["message"]!;
        Assert.StartsWith("No active Anthropic gateway: 2 Anthropic gateways are disabled.", message);
        Assert.Empty(_upstream.Requests);
        Assert.Empty(_recorded);
    }

    [Fact]
    public async Task CountTokens_NoActiveAnthropicGateway_Replies503ApiError()
    {
        _primary.Disable();
        UseGateways(_primary);

        await CreateSut().RelayCountTokensAsync(Request(OriginalBody(stream: false)), _sink);

        AssertAnthropicError(503, "api_error");
        var message = (string)JsonNode.Parse(_sink.Reply!.Body)!["error"]!["message"]!;
        Assert.StartsWith("No active Anthropic gateway: 1 Anthropic gateway is disabled.", message);
        Assert.Empty(_upstream.Requests);
    }

    [Fact]
    public async Task AnthropicApiKeyGateway_IsUsedAsAFailoverTarget()
    {
        var company = CreateGateway("Company", 2, "claude-opus-5-5", providerType: AnthropicProviderTypes.ApiKey);
        UseGateways(CreateGateway("Primary", 1, "claude-opus-5-5"), company);
        _upstream.Answers("Primary", 429, "{}");
        _upstream.Streams("Company", Sse.TextReply("msg_company", 2, "Hi"));

        await RelayAsync();

        _sink.AssertWellFormed();
        Assert.Equal(["Primary", "Company"], SingleHistoryEntry().Attempts.Select(a => a.GatewayName));
    }

    // ---- non-streamed -----------------------------------------------------------------

    [Fact]
    public async Task NonStream_FailsOverAndReturnsServingBodyVerbatim()
    {
        const string body = """{"id":"msg_1","type":"message","content":[{"type":"text","text":"Hi"}],"usage":{"input_tokens":3,"output_tokens":17}}""";
        _upstream.Answers("Primary", 429, "{}");
        _upstream.Answers("Backup", 200, body);

        await RelayAsync(Request(OriginalBody(stream: false)));

        Assert.Equal(new RelayReply(200, body, "application/json"), _sink.Reply);
        Assert.All(_upstream.Requests, request => Assert.False(request.Stream));
        var entry = SingleHistoryEntry();
        Assert.Equal("Backup", entry.ServedByGatewayName);
        Assert.Equal(17, entry.TokensUsed);
        Assert.Equal(["HTTP 429", null], entry.Attempts.Select(attempt => attempt.FailureMessage));
    }

    [Theory]
    [InlineData(400)]
    [InlineData(413)]
    public async Task NonStream_400Or413_IsNotFailedOver(int status)
    {
        _upstream.Answers("Primary", status, "{\"type\":\"error\"}");

        await RelayAsync(Request(OriginalBody(stream: false)));

        Assert.Equal(status, _sink.Reply!.StatusCode);
        Assert.Single(_upstream.Requests);
        Assert.Equal(RoutingOutcome.Failed, SingleHistoryEntry().Outcome);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(408)]
    [InlineData(409)]
    [InlineData(429)]
    [InlineData(500)]
    [InlineData(503)]
    [InlineData(529)]
    public async Task NonStream_GatewayStatuses_FailOver(int status)
    {
        _upstream.Answers("Primary", status, "{}");
        _upstream.Answers("Backup", 200, "{}");

        await RelayAsync(Request(OriginalBody(stream: false)));

        Assert.Equal(200, _sink.Reply!.StatusCode);
        Assert.Equal(2, _upstream.Requests.Count);
    }

    [Fact]
    public async Task NonStream_ReplySlowerThanFirstEventTimeoutButWithinCompleteReplyTimeout_IsServed()
    {
        _options.FirstEventTimeoutSeconds = 1;
        _options.CompleteReplyTimeoutSeconds = 10;
        _upstream.AnswersAfter("Primary", TimeSpan.FromMilliseconds(1500), 200, """{"id":"msg_slow"}""");

        await RelayAsync(Request(OriginalBody(stream: false)));

        Assert.Equal(200, _sink.Reply!.StatusCode);
        Assert.Empty(_upstream.RequestsTo("Backup"));
        Assert.Equal("Primary", SingleHistoryEntry().ServedByGatewayName);
    }

    [Fact]
    public async Task NonStream_ReplySlowerThanCompleteReplyTimeout_FailsOver()
    {
        _options.CompleteReplyTimeoutSeconds = 1;
        _upstream.NeverAnswers("Primary");
        _upstream.Answers("Backup", 200, "{}");

        await RelayAsync(Request(OriginalBody(stream: false)));

        Assert.Equal(200, _sink.Reply!.StatusCode);
        Assert.Equal(["timed out", null], SingleHistoryEntry().Attempts.Select(attempt => attempt.FailureMessage));
    }

    [Theory]
    [InlineData(60, 120, 600, true)]
    [InlineData(0, 120, 600, false)]
    [InlineData(60, 0, 600, false)]
    [InlineData(60, 120, 0, false)]
    public void MessagesRelayOptions_RequireEveryTimeoutToBePositive(int first, int idle, int complete, bool expected) =>
        Assert.Equal(expected, new MessagesRelayOptions
        {
            FirstEventTimeoutSeconds = first,
            StreamIdleTimeoutSeconds = idle,
            CompleteReplyTimeoutSeconds = complete,
        }.IsValid());

    [Fact]
    public async Task CountTokens_FailsOverAndRecordsNoHistory()
    {
        _upstream.Throws("Primary", new UpstreamUnreachableException());
        _upstream.Answers("Backup", 200, """{"input_tokens":42}""");

        await CreateSut().RelayCountTokensAsync(Request(OriginalBody(stream: false)), _sink);

        Assert.Equal(new RelayReply(200, """{"input_tokens":42}""", "application/json"), _sink.Reply);
        Assert.All(_upstream.Requests, request => Assert.Equal(AnthropicMessagesEndpoint.CountTokens, request.Endpoint));
        Assert.Empty(_recorded);
    }

    [Fact]
    public async Task HistoryStoreFailure_DoesNotChangeTheReply()
    {
        _historyStore.AddAsync(Arg.Any<RoutingHistoryEntry>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("db down")));
        _upstream.Streams("Primary", Sse.TextReply("msg_1", 1, "Hi"));

        await RelayAsync();

        _sink.AssertWellFormed();
    }

    [Fact]
    public void ServerSentEvent_WireFormat_WritesOneDataLinePerPayloadLine()
    {
        var sseEvent = new ServerSentEvent("message_start", "{\"a\":1,\r\n\"b\":2}");

        Assert.Equal("event: message_start\ndata: {\"a\":1,\ndata: \"b\":2}\n\n", sseEvent.ToWireFormat());
    }

    private void AssertAnthropicError(int status, string errorType)
    {
        var reply = Assert.IsType<RelayReply>(_sink.Reply);
        Assert.Equal(status, reply.StatusCode);
        var error = JsonNode.Parse(reply.Body)!;
        Assert.Equal("error", (string?)error["type"]);
        Assert.Equal(errorType, (string?)error["error"]!["type"]);
        Assert.False(string.IsNullOrWhiteSpace((string?)error["error"]!["message"]));
    }

    private sealed class UpstreamUnreachableException()
        : Domain.Exceptions.GatewayProviderException("Anthropic gateway could not be reached");
}
