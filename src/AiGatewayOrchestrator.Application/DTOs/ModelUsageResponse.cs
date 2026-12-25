namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class ModelUsageResponse
{
    public string ModelId { get; set; } = "";
    /// <summary>Calls the gateway finished serving with this model.</summary>
    public long Requests { get; set; }
    /// <summary>Cached tokens not included.</summary>
    public long InputTokens { get; set; }
    public long CacheReadTokens { get; set; }
    public long CacheWriteTokens { get; set; }
    public long OutputTokens { get; set; }
}
