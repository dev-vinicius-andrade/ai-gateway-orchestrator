using System.Globalization;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.Services.Relay;

/// <summary>
/// The session timeline events of one relayed call. A switch or takeover is recorded when an
/// attempt starts after a failed one. Attempt, switch, takeover and completion events carry the
/// model the attempt used (a gateway may be tried with a mapped model, its primary model, then its fallbacks).
/// A muted timeline (count_tokens) records nothing; gateway health events are recorded by the
/// health tracker either way.
/// </summary>
internal sealed class RelayTimeline(IRelayEventRecorder recorder, RelayCallContext call, bool muted)
{
    private GatewayModelCandidate? _lastFailed;

    public RelayCallContext Call => call;

    public void RequestStarted(string? model, string? promptPreview, bool streamed) =>
        Record(new RelayEventDraft(RelayEventKinds.RequestStarted)
        {
            Model = model,
            PromptPreview = promptPreview,
            Detail = streamed ? "streamed" : "not streamed",
        });

    public void AttemptFailed(GatewayModelCandidate candidate, string reason)
    {
        _lastFailed = candidate;
        Record(RelayEventDraft.About(RelayEventKinds.AttemptFailed, candidate.Gateway) with { Detail = reason, Model = candidate.ModelId });
    }

    /// <summary>
    /// A gateway model is about to be tried. After a failed attempt this is a takeover when the
    /// client already received part of the reply, else a switch (unless it is the same gateway
    /// again: moving to a gateway's next model is shown by the failed attempt and the model of
    /// the next events).
    /// </summary>
    public void AttemptStarting(GatewayModelCandidate candidate, bool continuesReply, int deliveredBlocks)
    {
        if (_lastFailed is not { } failed)
            return;

        _lastFailed = null;
        if (continuesReply)
            Record(RelayEventDraft.About(RelayEventKinds.Takeover, candidate.Gateway) with
            {
                Detail = $"Continues the reply {failed.Label} broke off after {deliveredBlocks} content block{Plural(deliveredBlocks)}.",
                Model = candidate.ModelId,
            });
        else if (failed.Gateway.Id != candidate.Gateway.Id)
            Record(RelayEventDraft.About(RelayEventKinds.GatewaySwitched, candidate.Gateway) with
            {
                Detail = $"{failed.Label} -> {candidate.Label}",
                Model = candidate.ModelId,
            });
    }

    public void RetryWait(int failedRound, TimeSpan wait, string reason) =>
        Record(new RelayEventDraft(RelayEventKinds.RetryWait)
        {
            Detail = $"Round {failedRound} failed ({reason}); waiting {Seconds(wait)} s before round {failedRound + 1}.",
        });

    public void Completed(GatewayModelCandidate servedBy, RelayUsage usage, TimeSpan duration) =>
        Record(RelayEventDraft.About(RelayEventKinds.RequestCompleted, servedBy.Gateway) with
        {
            Model = servedBy.ModelId,
            InputTokens = usage.Tokens.InputTokens,
            OutputTokens = usage.Tokens.OutputTokens,
            Detail = usage.StopReason is { } stopReason
                ? $"stop_reason {stopReason} after {Seconds(duration)} s"
                : $"finished after {Seconds(duration)} s",
        });

    public void Failed(string reason) =>
        Record(new RelayEventDraft(RelayEventKinds.RequestFailed) { Detail = reason });

    private void Record(RelayEventDraft draft)
    {
        if (!muted)
            recorder.Record(call, draft);
    }

    private static string Seconds(TimeSpan duration) =>
        duration.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture);

    private static string Plural(int count) => count == 1 ? "" : "s";
}

/// <summary>Token usage and stop reason of a served call, as far as the gateway reported them.</summary>
internal sealed record RelayUsage(TokenUsage Tokens, string? StopReason);
