namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class GatewayRoutingStatusResponse
{
    public Guid GatewayId { get; set; }
    public string ProviderType { get; set; } = "";
    /// <summary>reachable | unreachable | unknown | disabled (inactive gateway, nothing was probed).</summary>
    public string Status { get; set; } = "unknown";
    /// <summary>Null when the status is unknown or disabled (no probe was performed).</summary>
    public DateTimeOffset? CheckedAt { get; set; }
    /// <summary>
    /// Short, secret-free reason for an unreachable, unknown or disabled status
    /// (e.g. "HTTP 401: credentials rejected", "timed out", "turned off for this gateway"); null when reachable.
    /// </summary>
    public string? Detail { get; set; }
}
