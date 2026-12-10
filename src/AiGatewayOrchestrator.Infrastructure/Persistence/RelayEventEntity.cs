namespace AiGatewayOrchestrator.Infrastructure.Persistence;

/// <summary>
/// Storage row of one session timeline event (table <c>RelayEvents</c>). Self-contained like the
/// routing history: no foreign key to the gateways, deleting a gateway never touches events.
/// </summary>
internal sealed class RelayEventEntity
{
    public Guid Id { get; set; }
    public string SessionKey { get; set; } = "";
    public Guid RequestId { get; set; }

    /// <summary>UTC. Stored as <see cref="DateTime"/> so it orders and compares on every provider (SQLite cannot with DateTimeOffset).</summary>
    public DateTime OccurredAt { get; set; }

    public string Kind { get; set; } = "";
    public Guid? GatewayId { get; set; }
    public string? GatewayName { get; set; }
    public string? Detail { get; set; }
    public string? Model { get; set; }
    public int? InputTokens { get; set; }
    public int? OutputTokens { get; set; }
    public string? PromptPreview { get; set; }
}
