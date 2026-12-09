namespace AiGatewayOrchestrator.Infrastructure.Persistence;

/// <summary>
/// Storage row of one routed prompt. Attempts are a JSON array (in the order tried) in a
/// text column, so the row stays self-contained: no foreign key to the gateway
/// configurations, deleting a gateway never touches history.
/// </summary>
internal sealed class RoutingHistoryEntryEntity
{
    public Guid Id { get; set; }

    /// <summary>UTC. Stored as <see cref="DateTime"/> so it orders on every provider (SQLite cannot order DateTimeOffset).</summary>
    public DateTime OccurredAt { get; set; }

    public string Outcome { get; set; } = "";
    public Guid? ServedByGatewayId { get; set; }
    public string? ServedByGatewayName { get; set; }
    public string? ModelUsed { get; set; }
    public int? TokensUsed { get; set; }
    public long DurationMs { get; set; }
    public string AttemptsJson { get; set; } = "[]";
}
