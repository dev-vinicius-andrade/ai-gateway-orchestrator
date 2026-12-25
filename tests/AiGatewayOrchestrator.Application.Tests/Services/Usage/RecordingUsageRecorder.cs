using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.Tests.Services.Usage;

/// <summary>Usage double: keeps every attempt that counts, in the order recorded.</summary>
internal sealed class RecordingUsageRecorder : IGatewayUsageRecorder
{
    private readonly List<GatewayUsage> _recorded = [];

    /// <summary>gateway/model requests input/cacheRead/cacheWrite/output, one line per counted attempt.</summary>
    public IReadOnlyList<string> Lines =>
        [.. _recorded.Select(usage =>
            $"{usage.GatewayName}/{usage.ModelId} x{usage.Requests} {usage.InputTokens}/{usage.CacheReadTokens}/{usage.CacheWriteTokens}/{usage.OutputTokens}")];

    public void RecordAttempt(GatewayConfiguration gateway, string modelId, TokenUsage tokens, bool served)
    {
        if (GatewayUsage.OfAttempt(DateTimeOffset.UnixEpoch, gateway, modelId, tokens, served) is { } usage)
            _recorded.Add(usage);
    }
}
