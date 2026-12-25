using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.Interfaces;

/// <summary>
/// Counts the tokens of gateway attempts without ever blocking or failing the caller: usage is
/// queued in memory, a background writer adds it to the daily totals.
/// </summary>
public interface IGatewayUsageRecorder
{
    /// <summary>
    /// Counts one attempt for today (UTC). <paramref name="served"/> is true when the gateway
    /// finished serving the call; an attempt that neither served nor reported tokens is ignored.
    /// </summary>
    void RecordAttempt(GatewayConfiguration gateway, string modelId, TokenUsage tokens, bool served);
}
