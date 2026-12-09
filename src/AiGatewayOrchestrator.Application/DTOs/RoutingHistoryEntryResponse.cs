using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class RoutingHistoryEntryResponse
{
    private const string SucceededOutcome = "succeeded";
    private const string FailedOutcome = "failed";

    public Guid Id { get; set; }
    /// <summary>When routing started, UTC.</summary>
    public DateTimeOffset OccurredAt { get; set; }
    /// <summary>succeeded | failed.</summary>
    public string Outcome { get; set; } = FailedOutcome;
    /// <summary>Null when every attempt failed.</summary>
    public Guid? ServedByGatewayId { get; set; }
    /// <summary>Gateway name at routing time; null when every attempt failed.</summary>
    public string? ServedByGatewayName { get; set; }
    public string? ModelUsed { get; set; }
    public int? TokensUsed { get; set; }
    /// <summary>Wall-clock duration of the whole routing, every attempt included.</summary>
    public long DurationMs { get; set; }
    /// <summary>In the order tried.</summary>
    public IReadOnlyList<RoutingAttemptResponse> Attempts { get; set; } = [];

    public static explicit operator RoutingHistoryEntryResponse(RoutingHistoryEntry entry) =>
        new()
        {
            Id = entry.Id,
            OccurredAt = entry.OccurredAt.ToUniversalTime(),
            Outcome = entry.Outcome == RoutingOutcome.Succeeded ? SucceededOutcome : FailedOutcome,
            ServedByGatewayId = entry.ServedByGatewayId,
            ServedByGatewayName = entry.ServedByGatewayName,
            ModelUsed = entry.ModelUsed,
            TokensUsed = entry.TokensUsed,
            DurationMs = entry.DurationMs,
            Attempts = entry.Attempts.Select(attempt => (RoutingAttemptResponse)attempt).ToList(),
        };
}
