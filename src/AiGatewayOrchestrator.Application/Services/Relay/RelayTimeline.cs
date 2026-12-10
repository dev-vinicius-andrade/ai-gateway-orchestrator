using System.Globalization;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Application.Services.Relay;

/// <summary>
/// The session timeline events of one relayed call. A switch or takeover is recorded when an
/// attempt starts after a failed one. A muted timeline (count_tokens) records nothing; gateway
/// health events are recorded by the health tracker either way.
/// </summary>
internal sealed class RelayTimeline(IRelayEventRecorder recorder, RelayCallContext call, bool muted)
{
    private GatewayConfiguration? _lastFailed;

    public RelayCallContext Call => call;

    public void RequestStarted(string? model, string? promptPreview, bool streamed) =>
        Record(new RelayEventDraft(RelayEventKinds.RequestStarted)
        {
            Model = model,
            PromptPreview = promptPreview,
            Detail = streamed ? "streamed" : "not streamed",
        });

    public void AttemptFailed(GatewayConfiguration gateway, string reason)
    {
        _lastFailed = gateway;
        Record(RelayEventDraft.About(RelayEventKinds.AttemptFailed, gateway) with { Detail = reason });
    }

    /// <summary>
    /// A gateway is about to be tried. After a failed attempt this is a takeover when the client
    /// already received part of the reply, else a switch (unless it is the same gateway again).
    /// </summary>
    public void AttemptStarting(GatewayConfiguration gateway, bool continuesReply, int deliveredBlocks)
    {
        if (_lastFailed is not { } failed)
            return;

        _lastFailed = null;
        if (continuesReply)
            Record(RelayEventDraft.About(RelayEventKinds.Takeover, gateway) with
            {
                Detail = $"Continues the reply {failed.Name} broke off after {deliveredBlocks} content block{Plural(deliveredBlocks)}.",
            });
        else if (failed.Id != gateway.Id)
            Record(RelayEventDraft.About(RelayEventKinds.GatewaySwitched, gateway) with { Detail = $"{failed.Name} -> {gateway.Name}" });
    }

    public void RetryWait(int failedRound, TimeSpan wait, string reason) =>
        Record(new RelayEventDraft(RelayEventKinds.RetryWait)
        {
            Detail = $"Round {failedRound} failed ({reason}); waiting {Seconds(wait)} s before round {failedRound + 1}.",
        });

    public void Completed(GatewayConfiguration gateway, RelayUsage usage, TimeSpan duration) =>
        Record(RelayEventDraft.About(RelayEventKinds.RequestCompleted, gateway) with
        {
            Model = gateway.ModelId,
            InputTokens = usage.InputTokens,
            OutputTokens = usage.OutputTokens,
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
internal sealed record RelayUsage(int? InputTokens, int? OutputTokens, string? StopReason);
