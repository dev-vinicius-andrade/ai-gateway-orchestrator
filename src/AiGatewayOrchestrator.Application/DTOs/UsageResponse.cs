namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class UsageResponse
{
    public int Days { get; set; }
    /// <summary>First UTC day, inclusive.</summary>
    public DateOnly From { get; set; }
    /// <summary>Last UTC day (today), inclusive.</summary>
    public DateOnly To { get; set; }
    /// <summary>Most tokens first; gateways without usage are absent.</summary>
    public IReadOnlyList<GatewayUsageResponse> Gateways { get; set; } = [];
}
