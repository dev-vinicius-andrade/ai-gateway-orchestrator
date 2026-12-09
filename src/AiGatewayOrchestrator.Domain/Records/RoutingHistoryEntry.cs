using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Domain.Records;

/// <summary>
/// Record of one routed prompt: when it happened, how long the whole routing took, which
/// gateway served it (if any) and every attempt in the order tried. Holds no prompt or
/// response content and no credentials.
/// </summary>
public sealed record RoutingHistoryEntry(
    Guid Id,
    DateTimeOffset OccurredAt,
    RoutingOutcome Outcome,
    Guid? ServedByGatewayId,
    string? ServedByGatewayName,
    string? ModelUsed,
    int? TokensUsed,
    long DurationMs,
    IReadOnlyList<RoutingAttempt> Attempts)
{
    public static RoutingHistoryEntry Served(
        DateTimeOffset occurredAt,
        TimeSpan duration,
        IReadOnlyList<RoutingAttempt> attempts,
        GatewayConfiguration servedBy,
        GatewayResponse response)
    {
        ArgumentNullException.ThrowIfNull(attempts);
        ArgumentNullException.ThrowIfNull(servedBy);
        ArgumentNullException.ThrowIfNull(response);

        return new RoutingHistoryEntry(
            Guid.CreateVersion7(occurredAt),
            occurredAt.ToUniversalTime(),
            RoutingOutcome.Succeeded,
            servedBy.Id,
            servedBy.Name,
            response.ModelUsed,
            response.TokensUsed,
            ToDurationMs(duration),
            [.. attempts]);
    }

    public static RoutingHistoryEntry Failed(
        DateTimeOffset occurredAt,
        TimeSpan duration,
        IReadOnlyList<RoutingAttempt> attempts)
    {
        ArgumentNullException.ThrowIfNull(attempts);

        return new RoutingHistoryEntry(
            Guid.CreateVersion7(occurredAt),
            occurredAt.ToUniversalTime(),
            RoutingOutcome.Failed,
            ServedByGatewayId: null,
            ServedByGatewayName: null,
            ModelUsed: null,
            TokensUsed: null,
            ToDurationMs(duration),
            [.. attempts]);
    }

    private static long ToDurationMs(TimeSpan duration) =>
        Math.Max(0L, (long)duration.TotalMilliseconds);
}
