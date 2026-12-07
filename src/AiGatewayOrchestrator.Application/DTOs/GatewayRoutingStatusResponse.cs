namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class GatewayRoutingStatusResponse
{
    public Guid GatewayId { get; set; }
    public string ProviderType { get; set; } = "";
    /// <summary>reachable | unreachable | unknown.</summary>
    public string Status { get; set; } = "unknown";
    /// <summary>Null when the status is unknown (no probe was performed).</summary>
    public DateTimeOffset? CheckedAt { get; set; }
}
