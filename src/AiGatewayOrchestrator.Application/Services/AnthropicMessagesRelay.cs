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
/// Inactive gateways (turned off, or their provider type disabled in the server configuration)
/// and gateways the circuit breaker marked down are skipped.
/// <list type="bullet">
/// <item>Each gateway is tried with its primary model, then with each of its fallback models
/// (<see cref="GatewayConfiguration.FallbackModelIds"/>) before the next gateway: every
/// (gateway, model) pair is one attempt. <see cref="ModelFailoverPolicy"/> decides what a
/// failure means: a model-level failure (403, 404, 429, 529, a 400 mentioning the model) moves
/// on to the gateway's next model; a gateway-level one (network error, timeout, 401, other
/// 5xx, ...) skips the gateway's remaining models. Other 400s and 413 go back verbatim.</item>
/// <item>When one of a gateway's model mappings matches the model the client asked for
/// (<see cref="GatewayConfiguration.ModelsFor"/>), the mapped model is tried before the primary one,
/// without the gateway's default effort.</item>
/// <item>A gateway that dies in the middle of a streamed reply is taken over by the next
/// candidate (see <see cref="MessagesStreamTakeover"/>) so the client still receives one complete message.</item>
/// <item>When every gateway of a round failed, the relay waits (<see cref="MessagesRelayOptions.RetryDelays"/>)
/// and starts another round, until a gateway answers or the call's retry budget runs out. A streamed
/// call is committed as an event stream at the first wait and receives a <c>ping</c> every 10 s while
/// it waits; from then on errors reach the client as an <c>error</c> event.</item>
/// </list>
/// Every attempt's outcome is reported to the gateway health tracker, except a model-level
/// failure on a model that is not the gateway's last one; every step of a
/// <c>/v1/messages</c> call is recorded on its session's timeline. Gateway-produced errors use
/// Anthropic's error shape. One routing history entry is recorded per <c>/v1/messages</c> call
/// (best effort, no content, its id is the call's request id); none when the client went away.
/// The tokens each <c>/v1/messages</c> attempt reported go to the usage recorder as soon as the
/// attempt ends, so an interrupted attempt and a client that went away are counted too.
/// </summary>
public sealed class AnthropicMessagesRelay(
    IGatewayConfigurationRepository configurationRepository,
    IProviderTypePolicy providerTypePolicy,
    IAnthropicMessagesUpstream upstream,
    IRoutingHistoryStore historyStore,
    IGatewayUsageRecorder usageRecorder,
    IGatewayHealthTracker healthTracker,
    IRelayEventRecorder eventRecorder,
    IOptions<MessagesRelayOptions> options,
    IOptions<SessionsOptions> sessionsOptions,
    TimeProvider timeProvider,
    ILogger<AnthropicMessagesRelay> logger) : IAnthropicMessagesRelay
{
    /// <summary>While a streamed call waits for its next round, the client receives a <c>ping</c> this often.</summary>
    public static readonly TimeSpan KeepAliveInterval = TimeSpan.FromSeconds(10);

    private const int ServiceUnavailable = 503;
    private const int Overloaded = 529;

    // Floor of the wait while every gateway is down, so a down period that just ended never spins the loop.
    private static readonly TimeSpan MinimumDownWait = TimeSpan.FromSeconds(1);

    private static readonly ServerSentEvent KeepAlivePing = new("ping", """{"type":"ping"}""");

    private readonly RetrySchedule _schedule = new(options.Value.ParseRetryDelays());

    public async Task RelayMessagesAsync(MessagesRelayRequest request, IMessagesResponseSink sink, CancellationToken cancellationToken = default)
    {
        var call = StartCall(request, AnthropicMessagesEndpoint.Messages, sink, muted: false);
        call.Timeline.RequestStarted(RelayJson.GetString(request.Body, "model"), PreviewOf(request), request.IsStreaming);
        try
        {
            await RelayMessagesCoreAsync(call, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            call.Timeline.Failed("The client disconnected.");
            throw;
        }
    }

    public async Task RelayCountTokensAsync(MessagesRelayRequest request, IMessagesResponseSink sink, CancellationToken cancellationToken = default)
    {
        var call = StartCall(request, AnthropicMessagesEndpoint.CountTokens, sink, muted: true);
        var selection = await SelectGatewaysAsync(cancellationToken);
        if (selection.Active.Count == 0)
        {
            await ReplyUnavailableAsync(selection, sink, cancellationToken);
            return;
        }

        await RelayCompleteAsync(call, selection, cancellationToken);
    }

    private MessagesRelayOptions Settings => options.Value;

    private async Task RelayMessagesCoreAsync(RelayCall call, CancellationToken cancellationToken)
    {
        var selection = await SelectGatewaysAsync(cancellationToken);
        if (selection.Active.Count == 0)
        {
            call.Timeline.Failed(selection.UnavailableMessage);
            await ReplyUnavailableAsync(selection, call.Sink, cancellationToken);
            return;
        }

        await (call.Request.IsStreaming
            ? RelayStreamAsync(call, selection, cancellationToken)
            : RelayCompleteAsync(call, selection, cancellationToken));
        var duration = timeProvider.GetElapsedTime(call.StartedTimestamp);
        RecordOutcome(call, duration);
        await RecordHistoryAsync(call.Run.ToHistoryEntry(call.StartedAt, duration, call.Context.RequestId), cancellationToken);
    }

    private RelayCall StartCall(MessagesRelayRequest request, AnthropicMessagesEndpoint endpoint, IMessagesResponseSink sink, bool muted)
    {
        var startedAt = timeProvider.GetUtcNow();
        var context = new RelayCallContext(ClaudeCodeSession.ResolveKey(request), Guid.CreateVersion7(startedAt));
        var timeline = new RelayTimeline(eventRecorder, context, muted);
        return new RelayCall(request, endpoint, sink, timeline, startedAt, timeProvider.GetTimestamp());
    }

    private string? PreviewOf(MessagesRelayRequest request) =>
        sessionsOptions.Value.StorePromptPreview ? PromptPreview.From(request.Body) : null;

    private async Task<GatewaySelection> SelectGatewaysAsync(CancellationToken cancellationToken)
    {
        var configurations = await configurationRepository.GetAllOrderedByPriorityAsync(cancellationToken);
        var board = await healthTracker.GetBoardAsync(cancellationToken);
        var activeGateways = configurations.Where(IsActive).ToList();
        var anthropicGateways = activeGateways.Where(IsAnthropicGateway).ToList();
        var eligibleGateways = anthropicGateways.Where(gateway => !board.IsDown(gateway.Id)).ToList();
        LogInactiveGateways(configurations.Except(activeGateways));
        LogSkippedGateways(activeGateways.Except(anthropicGateways));
        LogDownGateways(anthropicGateways.Except(eligibleGateways), board);

        return new GatewaySelection(
            anthropicGateways,
            eligibleGateways,
            board,
            healthTracker.MaxTrips,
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

    private void LogDownGateways(IEnumerable<GatewayConfiguration> down, GatewayHealthBoard board)
    {
        foreach (var configuration in down)
            logger.LogDebug(
                "Messages relay skips gateway {GatewayName}: marked down until {DownUntil}",
                configuration.Name,
                board.Of(configuration.Id).DownUntil);
    }

    private static Task ReplyUnavailableAsync(GatewaySelection selection, IMessagesResponseSink sink, CancellationToken cancellationToken) =>
        sink.ReplyAsync(RelayReply.AnthropicError(ServiceUnavailable, "api_error", selection.UnavailableMessage), cancellationToken);

    // ---- non-streamed relay -------------------------------------------------------------

    private async Task RelayCompleteAsync(RelayCall call, GatewaySelection selection, CancellationToken cancellationToken)
    {
        var reply = await CompleteRoundsAsync(call, selection, cancellationToken) ?? AllFailedReply(call.Run);
        await call.Sink.ReplyAsync(reply, cancellationToken);
    }

    private async Task<RelayReply?> CompleteRoundsAsync(RelayCall call, GatewaySelection selection, CancellationToken cancellationToken)
    {
        for (var round = 1; ; round++)
        {
            var reply = await FirstDecisiveReplyAsync(call, selection, cancellationToken);
            if (reply is not null)
                return reply;

            if (await NextRoundAsync(call, round, selection, Settings.NonStreamMaxRetryDuration, keepAlive: false, cancellationToken) is not { } next)
                return null;

            selection = next;
        }
    }

    private async Task<RelayReply?> FirstDecisiveReplyAsync(RelayCall call, GatewaySelection selection, CancellationToken cancellationToken)
    {
        call.Run.NoteRound(selection);
        foreach (var gateway in selection.Eligible)
        {
            var reply = await GatewayDecisiveReplyAsync(call, gateway, selection.Board, cancellationToken);
            if (reply is not null)
                return reply;
        }

        return null;
    }

    // The gateway's models in order, until one answers decisively or a failure is not about the model.
    private async Task<RelayReply?> GatewayDecisiveReplyAsync(
        RelayCall call,
        GatewayConfiguration gateway,
        GatewayHealthBoard board,
        CancellationToken cancellationToken)
    {
        foreach (var candidate in GatewayModelCandidate.ListFor(gateway, call.RequestedModel))
        {
            var attempt = await TryCompleteAsync(call, candidate, board, cancellationToken);
            if (attempt.Verdict is not AttemptVerdict.NextModel)
                return attempt.Reply;
        }

        return null;
    }

    private async Task<CompleteAttempt> TryCompleteAsync(
        RelayCall call,
        GatewayModelCandidate candidate,
        GatewayHealthBoard board,
        CancellationToken cancellationToken)
    {
        call.Timeline.AttemptStarting(candidate, continuesReply: false, deliveredBlocks: 0);
        // A non-streamed reply arrives only once the whole generation is done: one deadline
        // for the complete reply, never restarted.
        using var timeout = new AttemptTimeout(cancellationToken, Settings.CompleteReplyTimeout, Settings.CompleteReplyTimeout);
        try
        {
            using var reply = await upstream.SendAsync(
                UpstreamRequest(call, candidate, board, call.Request.Body, stream: false),
                timeout.Token);
            return await ClassifyCompleteReplyAsync(call, candidate, reply);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            return CompleteAttempt.Failed(await RecordFailoverAsync(call, candidate, AttemptFailure.From(ex)));
        }
    }

    private async Task<CompleteAttempt> ClassifyCompleteReplyAsync(RelayCall call, GatewayModelCandidate candidate, UpstreamReply reply)
    {
        if (reply.IsSuccess)
        {
            var usage = ReadUsage(reply.Body);
            call.Run.RecordServed(candidate);
            call.Run.RecordStopReason(usage.StopReason);
            RecordAttemptUsage(call, candidate, usage.Tokens);
            await ReportSuccessAsync(call, candidate.Gateway);
            return CompleteAttempt.Finished(RelayReply.Verbatim(reply));
        }

        if (ModelFailoverPolicy.Classify(reply.StatusCode, reply.Body) is not FailoverStep.RejectRequest)
            return CompleteAttempt.Failed(await RecordFailoverAsync(call, candidate, AttemptFailure.FromReply(reply)));

        call.Run.RecordRejected(candidate, DescribeStatus(reply.StatusCode));
        return CompleteAttempt.Finished(RelayReply.Verbatim(reply));
    }

    // ---- streamed relay -----------------------------------------------------------------

    private async Task RelayStreamAsync(RelayCall call, GatewaySelection selection, CancellationToken cancellationToken)
    {
        var takeover = new MessagesStreamTakeover();
        if (!await StreamRoundsAsync(call, selection, takeover, cancellationToken))
            await FinishAllFailedAsync(call, takeover, cancellationToken);

        call.Run.RecordStopReason(takeover.StopReason);
    }

    private async Task<bool> StreamRoundsAsync(
        RelayCall call,
        GatewaySelection selection,
        MessagesStreamTakeover takeover,
        CancellationToken cancellationToken)
    {
        for (var round = 1; ; round++)
        {
            if (await StreamThroughGatewaysAsync(call, selection, takeover, cancellationToken))
                return true;

            if (await NextRoundAsync(call, round, selection, Settings.StreamMaxRetryDuration, keepAlive: true, cancellationToken) is not { } next)
                return false;

            selection = next;
        }
    }

    private async Task<bool> StreamThroughGatewaysAsync(
        RelayCall call,
        GatewaySelection selection,
        MessagesStreamTakeover takeover,
        CancellationToken cancellationToken)
    {
        call.Run.NoteRound(selection);
        foreach (var gateway in selection.Eligible)
        {
            if (await StreamThroughModelsAsync(call, gateway, selection.Board, takeover, cancellationToken))
                return true;
        }

        return false;
    }

    // The gateway's models in order, until the call is finished or a failure is not about the model.
    // Each model is a takeover candidate of its own, so a reply can move between models of one gateway.
    private async Task<bool> StreamThroughModelsAsync(
        RelayCall call,
        GatewayConfiguration gateway,
        GatewayHealthBoard board,
        MessagesStreamTakeover takeover,
        CancellationToken cancellationToken)
    {
        foreach (var candidate in GatewayModelCandidate.ListFor(gateway, call.RequestedModel))
        {
            var verdict = await TryStreamAsync(call, candidate, board, takeover, cancellationToken);
            if (verdict is not AttemptVerdict.NextModel)
                return verdict is AttemptVerdict.Finished;
        }

        return false;
    }

    /// <summary>Streams one gateway model's reply into the client message.</summary>
    private async Task<AttemptVerdict> TryStreamAsync(
        RelayCall call,
        GatewayModelCandidate candidate,
        GatewayHealthBoard board,
        MessagesStreamTakeover takeover,
        CancellationToken cancellationToken)
    {
        call.Timeline.AttemptStarting(candidate, takeover.Committed, takeover.DeliveredBlockCount);
        var body = takeover.BuildAttemptBody(call.Request.Body);
        takeover.BeginAttempt();
        using var timeout = new AttemptTimeout(cancellationToken, Settings.FirstEventTimeout, Settings.StreamIdleTimeout);
        try
        {
            using var reply = await upstream.SendAsync(UpstreamRequest(call, candidate, board, body, stream: true), timeout.Token);
            return reply.Events is { } events
                ? await PumpAsync(call, candidate, events, takeover, timeout, cancellationToken)
                : await HandleCompleteReplyToStreamAsync(call, candidate, reply, takeover, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            return await HandleInterruptionAsync(call, candidate, AttemptFailure.From(ex), takeover, cancellationToken);
        }
        finally
        {
            // Also when the client went away: the gateway used what it reported until then.
            RecordAttemptUsage(call, candidate, takeover.AttemptUsage);
        }
    }

    private async Task<AttemptVerdict> PumpAsync(
        RelayCall call,
        GatewayModelCandidate candidate,
        IAsyncEnumerable<ServerSentEvent> events,
        MessagesStreamTakeover takeover,
        AttemptTimeout timeout,
        CancellationToken cancellationToken)
    {
        await using var upstreamEvents = events.GetAsyncEnumerator(timeout.Token);
        while (!takeover.Completed && await upstreamEvents.MoveNextAsync())
        {
            timeout.RestartIdle();
            await WriteAsync(call.Sink, takeover.Accept(upstreamEvents.Current), cancellationToken);
        }

        if (!takeover.Completed)
            return await HandleInterruptionAsync(call, candidate, AttemptFailure.Interrupted("stream ended before message_stop"), takeover, cancellationToken);

        call.Run.RecordServed(candidate);
        await ReportSuccessAsync(call, candidate.Gateway);
        return AttemptVerdict.Finished;
    }

    // A stream request answered with a complete (non-2xx) reply.
    private async Task<AttemptVerdict> HandleCompleteReplyToStreamAsync(
        RelayCall call,
        GatewayModelCandidate candidate,
        UpstreamReply reply,
        MessagesStreamTakeover takeover,
        CancellationToken cancellationToken)
    {
        var rejectsRequest = !takeover.Committed && ModelFailoverPolicy.Classify(reply.StatusCode, reply.Body) is FailoverStep.RejectRequest;
        if (!rejectsRequest)
            return await HandleInterruptionAsync(call, candidate, AttemptFailure.FromReply(reply), takeover, cancellationToken);

        call.Run.RecordRejected(candidate, DescribeStatus(reply.StatusCode));
        await RejectAsync(call, reply, cancellationToken);
        return AttemptVerdict.Finished;
    }

    // Before a keep-alive opened the client stream the gateway's answer goes back verbatim;
    // after it, only an error event can carry it.
    private static Task RejectAsync(RelayCall call, UpstreamReply reply, CancellationToken cancellationToken) =>
        call.StreamOpened
            ? call.Sink.WriteEventAsync(new ServerSentEvent("error", ErrorEventData(reply)), cancellationToken)
            : call.Sink.ReplyAsync(RelayReply.Verbatim(reply), cancellationToken);

    /// <summary>
    /// A gateway model failed. Before the client stream was committed this is a plain failover.
    /// After it, the next candidate takes the reply over, unless the reply is already usable:
    /// after the gateway's <c>message_delta</c> (only <c>message_stop</c> missing) the message
    /// is finished with that delta; after a delivered tool call it is finished with
    /// <c>stop_reason: tool_use</c>.
    /// </summary>
    private async Task<AttemptVerdict> HandleInterruptionAsync(
        RelayCall call,
        GatewayModelCandidate candidate,
        AttemptFailure failure,
        MessagesStreamTakeover takeover,
        CancellationToken cancellationToken)
    {
        if (!takeover.Committed)
            return await RecordFailoverAsync(call, candidate, failure);

        if (takeover.MessageDeltaReceived)
            return await FinishAfterMessageDeltaAsync(call, candidate, failure, takeover, cancellationToken);

        var interruption = failure with { Reason = $"stream interrupted after {takeover.DeliveredBlockCount} content blocks: {failure.Reason}" };
        if (!takeover.ToolUseDelivered)
            return await RecordFailoverAsync(call, candidate, interruption);

        logger.LogWarning("Gateway {GatewayName} failed after a tool call was delivered ({Reason}); finishing the message with stop_reason tool_use", candidate.Gateway.Name, interruption.Reason);
        call.Run.RecordServedAfterInterruption(candidate, interruption.Reason);
        await ReportFailureAsync(call, candidate.Gateway, interruption);
        await WriteAsync(call.Sink, takeover.FinishWithToolUse(), cancellationToken);
        return AttemptVerdict.Finished;
    }

    private async Task<AttemptVerdict> FinishAfterMessageDeltaAsync(
        RelayCall call,
        GatewayModelCandidate candidate,
        AttemptFailure failure,
        MessagesStreamTakeover takeover,
        CancellationToken cancellationToken)
    {
        var interruption = failure with { Reason = $"stream interrupted after message_delta: {failure.Reason}" };
        logger.LogWarning("Gateway {GatewayName} failed after its message_delta ({Reason}); finishing the message without a takeover", candidate.Gateway.Name, interruption.Reason);
        call.Run.RecordServedAfterInterruption(candidate, interruption.Reason);
        await ReportFailureAsync(call, candidate.Gateway, interruption);
        await WriteAsync(call.Sink, takeover.FinishAfterMessageDelta(), cancellationToken);
        return AttemptVerdict.Finished;
    }

    private static async Task FinishAllFailedAsync(RelayCall call, MessagesStreamTakeover takeover, CancellationToken cancellationToken)
    {
        if (!takeover.Committed && !call.StreamOpened)
        {
            await call.Sink.ReplyAsync(AllFailedReply(call.Run), cancellationToken);
            return;
        }

        await WriteAsync(call.Sink, takeover.Fail(call.Run.FailureSummary), cancellationToken);
    }

    private static async Task WriteAsync(IMessagesResponseSink sink, IReadOnlyList<ServerSentEvent> events, CancellationToken cancellationToken)
    {
        foreach (var sseEvent in events)
            await sink.WriteEventAsync(sseEvent, cancellationToken);
    }

    // ---- retry loop ---------------------------------------------------------------------

    /// <summary>
    /// After a failed round: the selection for the next round, after waiting; null when the call
    /// gives up (no retry loop, retry budget spent, or no active gateway left).
    /// </summary>
    private async Task<GatewaySelection?> NextRoundAsync(
        RelayCall call,
        int failedRound,
        GatewaySelection current,
        TimeSpan maxRetryDuration,
        bool keepAlive,
        CancellationToken cancellationToken)
    {
        if (NextWait(call, failedRound, current, maxRetryDuration) is not { } wait)
            return null;

        call.Timeline.RetryWait(failedRound, wait, DescribeRound(current));
        logger.LogInformation("Messages relay: round {Round} failed; next round in {WaitSeconds} s", failedRound, wait.TotalSeconds);
        await WaitAsync(call, wait, keepAlive, cancellationToken);
        return await NextSelectionAsync(call, cancellationToken);
    }

    private TimeSpan? NextWait(RelayCall call, int failedRound, GatewaySelection current, TimeSpan maxRetryDuration)
    {
        if (!_schedule.Enabled)
            return null;

        var wait = WaitBeforeNextRound(failedRound, current);
        if (maxRetryDuration <= TimeSpan.Zero)
            return wait;

        var remaining = call.StartedAt + maxRetryDuration - timeProvider.GetUtcNow();
        if (remaining > TimeSpan.Zero)
            return wait < remaining ? wait : remaining;

        call.Run.GiveUp($"Gave up after retrying for {maxRetryDuration:c}");
        return null;
    }

    // Every gateway down: wait until the first one is back, but never longer than the round delay.
    private TimeSpan WaitBeforeNextRound(int failedRound, GatewaySelection current)
    {
        var delay = _schedule.DelayAfter(failedRound);
        if (current.Eligible.Count > 0 || current.EarliestBackAt is not { } backAt)
            return delay;

        var untilBack = backAt - timeProvider.GetUtcNow();
        var capped = untilBack < delay ? untilBack : delay;
        var floor = MinimumDownWait < delay ? MinimumDownWait : delay;
        return capped < floor ? floor : capped;
    }

    private async Task WaitAsync(RelayCall call, TimeSpan wait, bool keepAlive, CancellationToken cancellationToken)
    {
        if (!keepAlive)
        {
            await Task.Delay(wait, timeProvider, cancellationToken);
            return;
        }

        await KeepAliveAsync(call, cancellationToken);
        for (var remaining = wait; remaining > TimeSpan.Zero; remaining -= KeepAliveInterval)
            await WaitSliceAsync(call, remaining, cancellationToken);
    }

    private async Task WaitSliceAsync(RelayCall call, TimeSpan remaining, CancellationToken cancellationToken)
    {
        if (remaining <= KeepAliveInterval)
        {
            await Task.Delay(remaining, timeProvider, cancellationToken);
            return;
        }

        await Task.Delay(KeepAliveInterval, timeProvider, cancellationToken);
        await KeepAliveAsync(call, cancellationToken);
    }

    // The first ping commits the response as 200 text/event-stream, so the client keeps waiting.
    private static async Task KeepAliveAsync(RelayCall call, CancellationToken cancellationToken)
    {
        await call.Sink.WriteEventAsync(KeepAlivePing, cancellationToken);
        call.StreamOpened = true;
    }

    private async Task<GatewaySelection?> NextSelectionAsync(RelayCall call, CancellationToken cancellationToken)
    {
        var selection = await SelectGatewaysAsync(cancellationToken);
        if (selection.Active.Count > 0)
            return selection;

        call.Run.GiveUp(selection.UnavailableMessage);
        return null;
    }

    private static string DescribeRound(GatewaySelection round) =>
        round.Eligible.Count == 0
            ? $"every active gateway is marked down: {round.DownSummary}"
            : round.Eligible.Count == 1 ? "the only eligible gateway failed" : $"all {round.Eligible.Count} eligible gateways failed";

    // ---- shared helpers -----------------------------------------------------------------

    private static UpstreamMessagesRequest UpstreamRequest(
        RelayCall call,
        GatewayModelCandidate candidate,
        GatewayHealthBoard board,
        JsonObject body,
        bool stream)
    {
        var gateway = candidate.Gateway;
        var generation = board.Of(gateway.Id).SessionGeneration;
        return new UpstreamMessagesRequest(gateway, call.Endpoint, WithUpstreamSession(call, gateway, generation, body), call.Request.Headers, stream)
        {
            SessionGeneration = generation,
            ModelId = candidate.ModelId,
            AddDefaultEffort = !candidate.IsMapped,
        };
    }

    // After repeated 502s a non-subscription gateway sees a new session id; a subscription
    // gateway's Claude Code traffic is never changed. Generation 0 leaves the body untouched.
    private static JsonObject WithUpstreamSession(RelayCall call, GatewayConfiguration gateway, int generation, JsonObject body)
    {
        if (generation == 0 || AnthropicProviderTypes.IsSubscription(gateway.ProviderType))
            return body;

        return ClaudeCodeSession.WithUpstreamSession(body, ClaudeCodeSession.UpstreamSessionId(call.Context.SessionKey, gateway.Id, generation));
    }

    /// <summary>
    /// Records a failed attempt and says where the call goes next. A model-level failure is
    /// reported to the health tracker only on the gateway's last model.
    /// </summary>
    private async Task<AttemptVerdict> RecordFailoverAsync(RelayCall call, GatewayModelCandidate candidate, AttemptFailure failure)
    {
        var verdict = failure.Step is FailoverStep.NextModel ? AttemptVerdict.NextModel : AttemptVerdict.NextGateway;
        logger.LogWarning(
            "Messages relay: gateway {GatewayName} failed with model {ModelId} ({Reason}); trying {NextCandidate}",
            candidate.Gateway.Name,
            candidate.ModelId,
            failure.Reason,
            verdict is AttemptVerdict.NextModel && !candidate.IsLastModel ? "its next model" : "the next gateway");
        call.Run.RecordFailure(candidate, failure.Reason);
        call.Timeline.AttemptFailed(candidate, failure.Reason);
        await ReportCountedFailureAsync(call, candidate, failure);
        return verdict;
    }

    private async Task ReportCountedFailureAsync(RelayCall call, GatewayModelCandidate candidate, AttemptFailure failure)
    {
        if (ModelFailoverPolicy.CountsAgainstGateway(failure.Step, candidate.IsLastModel))
            await ReportFailureAsync(call, candidate.Gateway, failure);
    }

    // Token counting calls generate nothing, so they are not usage.
    private void RecordAttemptUsage(RelayCall call, GatewayModelCandidate candidate, TokenUsage usage)
    {
        call.Run.RecordUsage(usage);
        if (call.Endpoint is AnthropicMessagesEndpoint.Messages)
            usageRecorder.RecordAttempt(candidate.Gateway, candidate.ModelId, usage, served: ReferenceEquals(call.Run.ServedBy, candidate));
    }

    // Health bookkeeping completes even when the client goes away right after the attempt.
    private Task ReportFailureAsync(RelayCall call, GatewayConfiguration gateway, AttemptFailure failure) =>
        healthTracker.ReportFailureAsync(gateway, failure.Reason, failure.StatusCode, call.Context, CancellationToken.None);

    private Task ReportSuccessAsync(RelayCall call, GatewayConfiguration gateway) =>
        healthTracker.ReportSuccessAsync(gateway, call.Context, CancellationToken.None);

    private static void RecordOutcome(RelayCall call, TimeSpan duration)
    {
        if (call.Run.ServedBy is { } servedBy)
            call.Timeline.Completed(servedBy, call.Run.Usage, duration);
        else
            call.Timeline.Failed(call.Run.OutcomeReason);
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

    // The gateway's own Anthropic error when it sent one, else an invalid_request_error naming the status.
    private static string ErrorEventData(UpstreamReply reply)
    {
        var error = TryParseObject(reply.Body);
        return RelayJson.GetString(error, "type") == "error" && error?["error"] is JsonObject
            ? error.ToJsonString(RelayJson.SerializerOptions)
            : RelayReply.ToErrorJson("invalid_request_error", DescribeStatus(reply.StatusCode));
    }

    private static RelayUsage ReadUsage(string? body)
    {
        var reply = TryParseObject(body);
        var usage = reply?["usage"] as JsonObject;
        return new RelayUsage(RelayJson.GetTokenUsage(usage), RelayJson.GetString(reply, "stop_reason"));
    }

    private static JsonObject? TryParseObject(string? json)
    {
        try
        {
            return JsonNode.Parse(json ?? "") as JsonObject;
        }
        catch (JsonException)
        {
            return null;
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

    /// <summary>
    /// Why one attempt failed: credential-free reason, the HTTP status when one was received, and
    /// where the call goes next (<see cref="ModelFailoverPolicy.ClassifyFailover"/>).
    /// </summary>
    private sealed record AttemptFailure(string Reason, int? StatusCode, FailoverStep Step)
    {
        public static AttemptFailure FromReply(UpstreamReply reply) =>
            new(DescribeStatus(reply.StatusCode), reply.StatusCode, ModelFailoverPolicy.ClassifyFailover(reply.StatusCode, reply.Body));

        public static AttemptFailure From(Exception exception)
        {
            int? statusCode = exception is GatewayProviderException { StatusCode: { } status } ? (int)status : null;
            return new(DescribeFailure(exception), statusCode, ModelFailoverPolicy.ClassifyFailover(statusCode, exception.Message));
        }

        /// <summary>The stream broke off without an HTTP status: always the gateway's failure.</summary>
        public static AttemptFailure Interrupted(string reason) => new(reason, StatusCode: null, FailoverStep.NextGateway);
    }

    /// <summary>Where a relayed call goes after one (gateway, model) attempt.</summary>
    private enum AttemptVerdict
    {
        /// <summary>The client got its answer (a reply, a rejection or a finished stream).</summary>
        Finished,

        /// <summary>Try the same gateway's next model; after its last model, the next gateway.</summary>
        NextModel,

        /// <summary>Skip the gateway's remaining models.</summary>
        NextGateway,
    }

    /// <summary>The outcome of one non-streamed attempt: the reply when it is decisive.</summary>
    private sealed record CompleteAttempt(RelayReply? Reply, AttemptVerdict Verdict)
    {
        public static CompleteAttempt Finished(RelayReply reply) => new(reply, AttemptVerdict.Finished);

        public static CompleteAttempt Failed(AttemptVerdict verdict) => new(Reply: null, verdict);
    }

    private sealed record GatewaySelection(
        IReadOnlyList<GatewayConfiguration> Active,
        IReadOnlyList<GatewayConfiguration> Eligible,
        GatewayHealthBoard Board,
        int MaxTrips,
        bool ConfiguredAny,
        int DisabledAnthropicCount)
    {
        public DateTimeOffset? EarliestBackAt => Board.EarliestBackAt(Active);

        public string DownSummary =>
            string.Join("; ", Active.Except(Eligible).Select(gateway => $"{gateway.Name}: {Board.DescribeDown(gateway.Id, MaxTrips)}"));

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

    /// <summary>One relayed call: what the client sent, where the answer goes, and what happened so far.</summary>
    private sealed class RelayCall(
        MessagesRelayRequest request,
        AnthropicMessagesEndpoint endpoint,
        IMessagesResponseSink sink,
        RelayTimeline timeline,
        DateTimeOffset startedAt,
        long startedTimestamp)
    {
        public MessagesRelayRequest Request => request;

        /// <summary>The model the client asked for, matched against each gateway's model mappings; null when it named none.</summary>
        public string? RequestedModel { get; } = RelayJson.GetString(request.Body, "model");
        public AnthropicMessagesEndpoint Endpoint => endpoint;
        public IMessagesResponseSink Sink => sink;
        public RelayTimeline Timeline => timeline;
        public RelayCallContext Context => timeline.Call;
        public RelayRun Run { get; } = new();
        public DateTimeOffset StartedAt => startedAt;
        public long StartedTimestamp => startedTimestamp;

        /// <summary>True once a keep-alive committed the client response as an event stream.</summary>
        public bool StreamOpened { get; set; }
    }

    /// <summary>Attempts and outcome of one relayed call, turned into a routing history entry at the end.</summary>
    private sealed class RelayRun
    {
        // A streamed call may retry for hours: the history entry keeps the latest attempts only.
        private const int MaxRecordedAttempts = 100;

        private readonly List<RoutingAttempt> _attempts = [];
        private int _attemptNumber;

        // Latest failure per gateway model, in the order they first failed.
        private readonly OrderedDictionary<CandidateKey, string> _failures = [];
        private TokenUsage _usage = TokenUsage.None;
        private string? _stopReason;
        private string? _rejection;
        private string? _gaveUp;
        private string? _allDown;

        public GatewayModelCandidate? ServedBy { get; private set; }

        public string FailureSummary
        {
            get
            {
                var summary = _failures.Count > 0
                    ? $"All Anthropic gateways failed: {string.Join("; ", _failures.Values)}"
                    : $"No Anthropic gateway could be tried: every active one is marked down ({_allDown})";
                return _gaveUp is null ? summary : $"{_gaveUp}. {summary}";
            }
        }

        /// <summary>Why the call ended without a reply: the gateway's rejection, else the failure summary.</summary>
        public string OutcomeReason => _rejection ?? FailureSummary;

        public RelayUsage Usage => new(_usage with { OutputTokens = OutputTokens }, _stopReason);

        private int OutputTokens => _usage.OutputTokens ?? 0;

        public void NoteRound(GatewaySelection selection)
        {
            if (selection.Eligible.Count == 0)
                _allDown = selection.DownSummary;
        }

        private void AddAttempt(RoutingAttempt attempt)
        {
            if (_attempts.Count == MaxRecordedAttempts)
                _attempts.RemoveAt(0);
            _attempts.Add(attempt);
        }

        public void RecordFailure(GatewayModelCandidate candidate, string reason)
        {
            AddAttempt(RoutingAttempt.Failure(++_attemptNumber, candidate.Gateway, reason, candidate.ModelId));
            _failures[new CandidateKey(candidate.Gateway.Id, candidate.ModelId)] = $"{candidate.Label}: {reason}";
        }

        /// <summary>The request was refused as invalid (400/413): failed attempt, no failover, outcome failed.</summary>
        public void RecordRejected(GatewayModelCandidate candidate, string reason)
        {
            AddAttempt(RoutingAttempt.Failure(++_attemptNumber, candidate.Gateway, reason, candidate.ModelId));
            _rejection = $"Rejected by {candidate.Label}: {reason}";
        }

        public void RecordServed(GatewayModelCandidate candidate)
        {
            AddAttempt(RoutingAttempt.Success(++_attemptNumber, candidate.Gateway, candidate.ModelId));
            ServedBy = candidate;
        }

        /// <summary>The gateway broke off after a tool call; the relay finished its message, so it counts as served.</summary>
        public void RecordServedAfterInterruption(GatewayModelCandidate candidate, string reason)
        {
            AddAttempt(RoutingAttempt.Failure(++_attemptNumber, candidate.Gateway, reason, candidate.ModelId));
            ServedBy = candidate;
        }

        /// <summary>Adds one attempt's tokens to the call's total.</summary>
        public void RecordUsage(TokenUsage usage) => _usage = _usage.Plus(usage);

        public void RecordStopReason(string? stopReason) => _stopReason = stopReason;

        public void GiveUp(string reason) => _gaveUp = reason;

        public RoutingHistoryEntry ToHistoryEntry(DateTimeOffset occurredAt, TimeSpan duration, Guid id) =>
            ServedBy is { } servedBy
                ? RoutingHistoryEntry.Served(occurredAt, duration, _attempts, servedBy.Gateway, new GatewayResponse("", servedBy.ModelId, OutputTokens), id, _usage)
                : RoutingHistoryEntry.Failed(occurredAt, duration, _attempts, id, _usage);

        private readonly record struct CandidateKey(Guid GatewayId, string ModelId);
    }
}
