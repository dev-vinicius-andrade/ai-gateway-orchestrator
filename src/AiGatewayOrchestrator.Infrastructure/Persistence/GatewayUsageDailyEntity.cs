namespace AiGatewayOrchestrator.Infrastructure.Persistence;

/// <summary>
/// Storage row of one UTC day's token totals for one gateway and model. No foreign key to the
/// gateway configurations: deleting a gateway keeps its usage.
/// </summary>
internal sealed class GatewayUsageDailyEntity
{
    public DateOnly Day { get; set; }
    public Guid GatewayId { get; set; }
    public string ModelId { get; set; } = "";

    /// <summary>Gateway name at the last increment.</summary>
    public string GatewayName { get; set; } = "";

    public long Requests { get; set; }
    public long InputTokens { get; set; }
    public long CacheReadTokens { get; set; }
    public long CacheWriteTokens { get; set; }
    public long OutputTokens { get; set; }

    /// <summary>UTC time of the last increment: tells which row carries a renamed gateway's newest name.</summary>
    public DateTime UpdatedAt { get; set; }
}
