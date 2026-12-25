namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class GatewayUsageResponse
{
    public Guid GatewayId { get; set; }
    /// <summary>The gateway's most recently recorded name; the gateway may no longer exist.</summary>
    public string GatewayName { get; set; } = "";
    /// <summary>Calls the gateway finished serving.</summary>
    public long Requests { get; set; }
    /// <summary>Cached tokens not included.</summary>
    public long InputTokens { get; set; }
    public long CacheReadTokens { get; set; }
    public long CacheWriteTokens { get; set; }
    public long OutputTokens { get; set; }
    /// <summary>Most tokens first.</summary>
    public IReadOnlyList<ModelUsageResponse> Models { get; set; } = [];
}
