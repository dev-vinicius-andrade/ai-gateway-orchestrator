using System.Text.Json;
using System.Text.Json.Nodes;
using AiGatewayOrchestrator.Application.Configuration;
using AiGatewayOrchestrator.Application.Exceptions;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Application.Services.Relay;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Application.Services;

/// <summary>
/// Anthropic-compatible <c>/v1/messages</c> relay for clients such as Claude Code, which send
/// the whole conversation on every turn: the request goes to the active Anthropic gateways
/// (<c>anthropic-subscription</c> and <c>anthropic-api-key</c>) in priority order, unchanged except for auth, model and a default effort.
/// Inactive gateways (turned off, or their provider type disabled in the server configuration) are skipped.
/// <list type="bullet">
/// <item>A gateway that fails before replying (network error, timeout, 401/403/404/408/409/429,
/// 5xx, 529) is replaced by the next one with the same body. 400 and 413 go back verbatim.</item>
/// <item>A gateway that dies in the middle of a streamed reply is taken over by the next one
/// (see <see cref="MessagesStreamTakeover"/>) so the client still receives one complete message.</item>
/// </list>
/// Gateway-produced errors use Anthropic's error shape. One routing history entry is recorded
/// per <c>/v1/messages</c> call (best effort, no content); none when the client went away.
/// </summary>
public sealed class AnthropicMessagesRelay(
    IGatewayConfigurationRepository configurationRepository,
    IProviderTypePolicy providerTypePolicy,
    IAnthropicMessagesUpstream upstream,
    IRoutingHistoryStore historyStore,
    IOptions<MessagesRelayOptions> options,
    TimeProvider timeProvider,
    ILogger<AnthropicMessagesRelay> logger) : IAnthropicMessagesRelay
{
    private const int ServiceUnavailable = 503;
    private const int Overloaded = 529;

    public async Task RelayMessagesAsync(MessagesRelayRequest request, IMessagesResponseSink sink, CancellationToken cancellationToken = default)
    {
        var occurredAt = timeProvider.GetUtcNow();
        var startedAt = timeProvider.GetTimestamp();

        var selection = await SelectGatewaysAsync(cancellationToken);
        if (selection.Gateways.Count == 0)
        {
            await ReplyUnavailableAsync(selection, sink, cancellationToken);
            return;
        }

        var run = request.IsStreaming
            ? await RelayStreamAsync(selection.Gateways, request, sink, cancellationToken)
            : await RelayCompleteAsync(selection.Gateways, request, AnthropicMessagesEndpoint.Messages, sink, cancellationToken);
        await RecordHistoryAsync(run.ToHistoryEntry(occurredAt, timeProvider.GetElapsedTime(startedAt)), cancellationToken);
    }

    public async Task RelayCountTokensAsync(MessagesRelayRequest request, IMessagesResponseSink sink, CancellationToken cancellationToken = default)
    {
        var selection = await SelectGatewaysAsync(cancellationToken);
        if (selection.Gateways.Count == 0)
        {
            await ReplyUnavailableAsync(selection, sink, cancellationToken);
            return;
        }

        await RelayCompleteAsync(selection.Gateways, request, AnthropicMessagesEndpoint.CountTokens, sink, cancellationToken);
    }

    private MessagesRelayOptions Settings => options.Value;

    private async Task<GatewaySelection> SelectGatewaysAsync(CancellationToken cancellationToken)
    {
        var configurations = await configurationRepository.GetAllOrderedByPriorityAsync(cancellationToken);
        var activeGateways = configurations.Where(IsActive).ToList();
        var anthropicGateways = activeGateways.Where(IsAnthropicGateway).ToList();
        LogInactiveGateways(configurations.Except(activeGateways));
        LogSkippedGateways(activeGateways.Except(anthropicGateways));

        return new GatewaySelection(
            anthropicGateways,
            ConfiguredAny: configurations.Count > 0,
            DisabledAnthropicCount: configurations.Count(configuration => IsAnthropicGateway(configuration) && !IsActive(configuration)));
    }

    private bool IsActive(GatewayConfiguration configuration) => providerTypePolicy.IsActive(configuration);

    private static bool IsAnthropicGateway(GatewayConfiguration configuration) =>
        AnthropicProviderTypes.IsAnthropic(configuration.ProviderType);

    private void LogInactiveGateways(IEnumerable<GatewayConfiguration> inactive)
    {
        foreach (var configuration in inactive)
            logger.LogDebug(
                "Messages relay skips gateway {GatewayName}: inactive ({GatewayActivity})",
                configuration.Name,
                providerTypePolicy.ActivityOf(configuration));
    }

    private void LogSkippedGateways(IEnumerable<GatewayConfiguration> skipped)
    {
        foreach (var configuration in skipped)
            logger.LogDebug(
                "Messages relay skips gateway {GatewayName}: provider type {ProviderType} does not speak the Anthropic Messages API",
                configuration.Name,
                configuration.ProviderType);
    }

    private static Task ReplyUnavailableAsync(GatewaySelection selection, IMessagesResponseSink sink, CancellationToken cancellationToken) =>
        sink.ReplyAsync(RelayReply.AnthropicError(ServiceUnavailable, "api_error", selection.UnavailableMessage), cancellationToken);

    // ---- non-streamed relay -------------------------------------------------------------

    private async Task<RelayRun> RelayCompleteAsync(
        IReadOnlyList<GatewayConfiguration> gateways,
        MessagesRelayRequest request,
        AnthropicMessagesEndpoint endpoint,
        IMessagesResponseSink sink,
        CancellationToken cancellationToken)
    {
        var run = new RelayRun();
        var reply = await FirstDecisiveReplyAsync(gateways, request, endpoint, run, cancellationToken) ?? AllFailedReply(run);
        await sink.ReplyAsync(reply, cancellationToken);
        return run;
    }

    private async Task<RelayReply?> FirstDecisiveReplyAsync(
        IReadOnlyList<GatewayConfiguration> gateways,
        MessagesRelayRequest request,
        AnthropicMessagesEndpoint endpoint,
        RelayRun run,
        CancellationToken cancellationToken)
    {
        foreach (var gateway in gateways)
        {
            var reply = await TryCompleteAsync(gateway, request, endpoint, run, cancellationToken);
            if (reply is not null)
                return reply;
        }

        return null;
    }

    private async Task<RelayReply?> TryCompleteAsync(
        GatewayConfiguration gateway,
        MessagesRelayRequest request,
        AnthropicMessagesEndpoint endpoint,
        RelayRun run,
        CancellationToken cancellationToken)
    {
        // A non-streamed reply arrives only once the whole generation is done: one deadline
        // for the complete reply, never restarted.
        using var timeout = new AttemptTimeout(cancellationToken, Settings.CompleteReplyTimeout, Settings.CompleteReplyTimeout);
        try
        {
            using var reply = await upstream.SendAsync(
                new UpstreamMessagesRequest(gateway, endpoint, request.Body, request.Headers, Stream: false),
                timeout.Token);
            return ClassifyCompleteReply(gateway, reply, run);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            RecordFailover(run, gateway, DescribeFailure(ex));
            return null;
        }
    }

    private RelayReply? ClassifyCompleteReply(GatewayConfiguration gateway, UpstreamReply reply, RelayRun run)
    {
        if (reply.IsSuccess)
        {
            run.RecordServed(gateway, ReadOutputTokens(reply.Body));
            return RelayReply.Verbatim(reply);
        }

        if (!UpstreamFailoverPolicy.RejectsRequest(reply.StatusCode))
        {
            RecordFailover(run, gateway, DescribeStatus(reply.StatusCode));
            return null;
        }

        run.RecordRejected(gateway, DescribeStatus(reply.StatusCode));
        return RelayReply.Verbatim(reply);
    }

    // ---- streamed relay -----------------------------------------------------------------

    private async Task<RelayRun> RelayStreamAsync(
        IReadOnlyList<GatewayConfiguration> gateways,
        MessagesRelayRequest request,
        IMessagesResponseSink sink,
        CancellationToken cancellationToken)
    {
        var run = new RelayRun();
        var takeover = new MessagesStreamTakeover();

        var finished = await StreamThroughGatewaysAsync(gateways, request, takeover, run, sink, cancellationToken);
        if (!finished)
            await FinishAllFailedAsync(takeover, run, sink, cancellationToken);

        run.RecordOutputTokens(takeover.OutputTokens);
        return run;
    }

    private async Task<bool> StreamThroughGatewaysAsync(
        IReadOnlyList<GatewayConfiguration> gateways,
        MessagesRelayRequest request,
        MessagesStreamTakeover takeover,
        RelayRun run,
        IMessagesResponseSink sink,
        CancellationToken cancellationToken)
    {
        foreach (var gateway in gateways)
        {
            if (await TryStreamAsync(gateway, request, takeover, run, sink, cancellationToken))
                return true;
        }

        return false;
    }

    /// <summary>Streams one gateway's reply into the client message. True when the call is finished.</summary>
    private async Task<bool> TryStreamAsync(
        GatewayConfiguration gateway,
        MessagesRelayRequest request,
        MessagesStreamTakeover takeover,
        RelayRun run,
        IMessagesResponseSink sink,
        CancellationToken cancellationToken)
    {
        var body = takeover.BuildAttemptBody(request.Body);
        takeover.BeginAttempt();
        using var timeout = new AttemptTimeout(cancellationToken, Settings.FirstEventTimeout, Settings.StreamIdleTimeout);
        try
        {
            using var reply = await upstream.SendAsync(
                new UpstreamMessagesRequest(gateway, AnthropicMessagesEndpoint.Messages, body, request.Headers, Stream: true),
                timeout.Token);
            return reply.Events is { } events
                ? await PumpAsync(gateway, events, takeover, timeout, run, sink, cancellationToken)
                : await HandleCompleteReplyToStreamAsync(gateway, reply, takeover, run, sink, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            return await HandleInterruptionAsync(gateway, DescribeFailure(ex), takeover, run, sink, cancellationToken);
        }
    }

    private async Task<bool> PumpAsync(
        GatewayConfiguration gateway,
        IAsyncEnumerable<ServerSentEvent> events,
        MessagesStreamTakeover takeover,
        AttemptTimeout timeout,
        RelayRun run,
        IMessagesResponseSink sink,
        CancellationToken cancellationToken)
    {
        await using var upstreamEvents = events.GetAsyncEnumerator(timeout.Token);
        while (!takeover.Completed && await upstreamEvents.MoveNextAsync())
        {
            timeout.RestartIdle();
            await WriteAsync(sink, takeover.Accept(upstreamEvents.Current), cancellationToken);
        }

        if (!takeover.Completed)
            return await HandleInterruptionAsync(gateway, "stream ended before message_stop", takeover, run, sink, cancellationToken);

        run.RecordServed(gateway, outputTokens: 0);
        return true;
    }

    // A stream request answered with a complete (non-2xx) reply.
    private async Task<bool> HandleCompleteReplyToStreamAsync(
        GatewayConfiguration gateway,
        UpstreamReply reply,
        MessagesStreamTakeover takeover,
        RelayRun run,
        IMessagesResponseSink sink,
        CancellationToken cancellationToken)
    {
        var rejectsRequest = !takeover.Committed && UpstreamFailoverPolicy.RejectsRequest(reply.StatusCode);
        if (!rejectsRequest)
            return await HandleInterruptionAsync(gateway, DescribeStatus(reply.StatusCode), takeover, run, sink, cancellationToken);

        run.RecordRejected(gateway, DescribeStatus(reply.StatusCode));
        await sink.ReplyAsync(RelayReply.Verbatim(reply), cancellationToken);
        return true;
    }

    /// <summary>
    /// A gateway failed. Before the client stream was committed this is a plain failover.
    /// After it, the next gateway takes the reply over, unless the reply is already usable:
    /// after the gateway's <c>message_delta</c> (only <c>message_stop</c> missing) the message
    /// is finished with that delta; after a delivered tool call it is finished with
    /// <c>stop_reason: tool_use</c>.
    /// </summary>
    private async Task<bool> HandleInterruptionAsync(
        GatewayConfiguration gateway,
        string reason,
        MessagesStreamTakeover takeover,
        RelayRun run,
        IMessagesResponseSink sink,
        CancellationToken cancellationToken)
    {
        if (!takeover.Committed)
        {
            RecordFailover(run, gateway, reason);
            return false;
        }

        if (takeover.MessageDeltaReceived)
            return await FinishAfterMessageDeltaAsync(gateway, reason, takeover, run, sink, cancellationToken);

        var interruption = $"stream interrupted after {takeover.DeliveredBlockCount} content blocks: {reason}";
        if (!takeover.ToolUseDelivered)
        {
            RecordFailover(run, gateway, interruption);
            return false;
        }

        logger.LogWarning("Gateway {GatewayName} failed after a tool call was delivered ({Reason}); finishing the message with stop_reason tool_use", gateway.Name, interruption);
        run.RecordServedAfterInterruption(gateway, interruption);
        await WriteAsync(sink, takeover.FinishWithToolUse(), cancellationToken);
        return true;
    }

    private async Task<bool> FinishAfterMessageDeltaAsync(
        GatewayConfiguration gateway,
        string reason,
        MessagesStreamTakeover takeover,
        RelayRun run,
        IMessagesResponseSink sink,
        CancellationToken cancellationToken)
    {
        var interruption = $"stream interrupted after message_delta: {reason}";
        logger.LogWarning("Gateway {GatewayName} failed after its message_delta ({Reason}); finishing the message without a takeover", gateway.Name, interruption);
        run.RecordServedAfterInterruption(gateway, interruption);
        await WriteAsync(sink, takeover.FinishAfterMessageDelta(), cancellationToken);
        return true;
    }

    private async Task FinishAllFailedAsync(MessagesStreamTakeover takeover, RelayRun run, IMessagesResponseSink sink, CancellationToken cancellationToken)
    {
        if (!takeover.Committed)
        {
            await sink.ReplyAsync(AllFailedReply(run), cancellationToken);
            return;
        }

        await WriteAsync(sink, takeover.Fail(run.FailureSummary), cancellationToken);
    }

    private static async Task WriteAsync(IMessagesResponseSink sink, IReadOnlyList<ServerSentEvent> events, CancellationToken cancellationToken)
    {
        foreach (var sseEvent in events)
            await sink.WriteEventAsync(sseEvent, cancellationToken);
    }

    // ---- shared helpers -----------------------------------------------------------------

    private void RecordFailover(RelayRun run, GatewayConfiguration gateway, string reason)
    {
        logger.LogWarning("Messages relay: gateway {GatewayName} failed ({Reason}); trying the next gateway", gateway.Name, reason);
        run.RecordFailure(gateway, reason);
    }

    private static RelayReply AllFailedReply(RelayRun run) =>
        RelayReply.AnthropicError(Overloaded, "overloaded_error", run.FailureSummary);

    private static string DescribeStatus(int statusCode) => $"HTTP {statusCode}";

    // Provider and interruption messages are credential-free by contract; anything else may
    // carry hosts, URLs or secrets, so only its type name is kept.
    private static string DescribeFailure(Exception exception) => exception switch
    {
        OperationCanceledException => "timed out",
        GatewayProviderException provider => provider.Message,
        UpstreamStreamInterruptedException interrupted => interrupted.Message,
        _ => $"unexpected error ({exception.GetType().Name})",
    };

    private static int ReadOutputTokens(string? body)
    {
        try
        {
            var usage = JsonNode.Parse(body ?? "")?["usage"] as JsonObject;
            return RelayJson.GetInt(usage, "output_tokens") ?? 0;
        }
        catch (JsonException)
        {
            return 0;
        }
    }

    // History is best effort: a failing store must never change what the client received.
    private async Task RecordHistoryAsync(RoutingHistoryEntry entry, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return;

        try
        {
            await historyStore.AddAsync(entry, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Recording routing history entry {RoutingHistoryEntryId} for a relayed Messages call failed", entry.Id);
        }
    }

    private sealed record GatewaySelection(IReadOnlyList<GatewayConfiguration> Gateways, bool ConfiguredAny, int DisabledAnthropicCount)
    {
        public string UnavailableMessage => (ConfiguredAny, DisabledAnthropicCount) switch
        {
            (false, _) => $"No gateway configurations exist. Configure at least one {AnthropicGatewayTypes} gateway.",
            (true, 0) => $"No Anthropic gateway is configured. The Messages relay only uses {AnthropicGatewayTypes} gateways.",
            (true, _) => $"No active Anthropic gateway: {DescribeDisabled(DisabledAnthropicCount)}. The Messages relay only uses {AnthropicGatewayTypes} gateways.",
        };

        private static string AnthropicGatewayTypes => string.Join(" or ", AnthropicProviderTypes.All);

        private static string DescribeDisabled(int count) =>
            count == 1 ? "1 Anthropic gateway is disabled" : $"{count} Anthropic gateways are disabled";
    }

    /// <summary>
    /// Per-attempt deadline linked to the client's token: the first-event timeout until the
    /// gateway produced headers and a first event, then the idle timeout restarted on every event.
    /// </summary>
    private sealed class AttemptTimeout : IDisposable
    {
        private readonly CancellationTokenSource _source;
        private readonly TimeSpan _idleTimeout;

        public AttemptTimeout(CancellationToken clientToken, TimeSpan firstEventTimeout, TimeSpan idleTimeout)
        {
            _source = CancellationTokenSource.CreateLinkedTokenSource(clientToken);
            _source.CancelAfter(firstEventTimeout);
            _idleTimeout = idleTimeout;
        }

        public CancellationToken Token => _source.Token;

        public void RestartIdle() => _source.CancelAfter(_idleTimeout);

        public void Dispose() => _source.Dispose();
    }

    /// <summary>Attempts and outcome of one relayed call, turned into a routing history entry at the end.</summary>
    private sealed class RelayRun
    {
        private readonly List<RoutingAttempt> _attempts = [];
        private readonly List<string> _failures = [];
        private GatewayConfiguration? _servedBy;
        private int _outputTokens;

        public string FailureSummary => $"All Anthropic gateways failed: {string.Join("; ", _failures)}";

        public void RecordFailure(GatewayConfiguration gateway, string reason)
        {
            _attempts.Add(RoutingAttempt.Failure(_attempts.Count + 1, gateway, reason));
            _failures.Add($"{gateway.Name}: {reason}");
        }

        /// <summary>The request was refused as invalid (400/413): failed attempt, no failover, outcome failed.</summary>
        public void RecordRejected(GatewayConfiguration gateway, string reason) =>
            _attempts.Add(RoutingAttempt.Failure(_attempts.Count + 1, gateway, reason));

        public void RecordServed(GatewayConfiguration gateway, int outputTokens)
        {
            _attempts.Add(RoutingAttempt.Success(_attempts.Count + 1, gateway));
            _servedBy = gateway;
            _outputTokens += outputTokens;
        }

        /// <summary>The gateway broke off after a tool call; the relay finished its message, so it counts as served.</summary>
        public void RecordServedAfterInterruption(GatewayConfiguration gateway, string reason)
        {
            _attempts.Add(RoutingAttempt.Failure(_attempts.Count + 1, gateway, reason));
            _servedBy = gateway;
        }

        public void RecordOutputTokens(int outputTokens) => _outputTokens += outputTokens;

        public RoutingHistoryEntry ToHistoryEntry(DateTimeOffset occurredAt, TimeSpan duration) =>
            _servedBy is { } servedBy
                ? RoutingHistoryEntry.Served(occurredAt, duration, _attempts, servedBy, new GatewayResponse("", servedBy.ModelId, _outputTokens))
                : RoutingHistoryEntry.Failed(occurredAt, duration, _attempts);
    }
}
