using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Domain.Records;

/// <summary>
/// Tokens one gateway used with one model on one UTC day: either what a single attempt adds to
/// that day, or the day's stored total. The gateway name is a snapshot taken at
/// <paramref name="RecordedAt"/>, so usage stays readable after the gateway is renamed or deleted.
/// </summary>
/// <param name="Requests">Calls the gateway finished serving; an interrupted or failed attempt adds tokens only.</param>
public sealed record GatewayUsage(
    DateTimeOffset RecordedAt,
    Guid GatewayId,
    string GatewayName,
    string ModelId,
    long Requests,
    long InputTokens,
    long CacheReadTokens,
    long CacheWriteTokens,
    long OutputTokens)
{
    /// <summary>The UTC calendar day the usage counts for.</summary>
    public DateOnly Day => DateOnly.FromDateTime(RecordedAt.UtcDateTime);

    /// <summary>What one attempt adds; null when there is nothing to count (not served and no token reported).</summary>
    public static GatewayUsage? OfAttempt(DateTimeOffset recordedAt, GatewayConfiguration gateway, string modelId, TokenUsage tokens, bool served)
    {
        ArgumentNullException.ThrowIfNull(gateway);
        ArgumentNullException.ThrowIfNull(modelId);
        ArgumentNullException.ThrowIfNull(tokens);
        if (!served && !tokens.HasTokens)
            return null;

        return new GatewayUsage(
            recordedAt.ToUniversalTime(),
            gateway.Id,
            gateway.Name,
            modelId,
            Requests: served ? 1 : 0,
            tokens.InputTokens ?? 0,
            tokens.CacheReadTokens ?? 0,
            tokens.CacheWriteTokens ?? 0,
            tokens.OutputTokens ?? 0);
    }
}
