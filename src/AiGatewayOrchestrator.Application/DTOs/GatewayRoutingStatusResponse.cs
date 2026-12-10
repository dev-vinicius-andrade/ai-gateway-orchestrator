namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class GatewayRoutingStatusResponse
{
    public Guid GatewayId { get; set; }
    public string ProviderType { get; set; } = "";
    /// <summary>reachable | unreachable | unknown | disabled (inactive gateway) | down (marked down by the circuit breaker); nothing is probed for disabled and down.</summary>
    public string Status { get; set; } = "unknown";
    /// <summary>Null when the status is unknown, disabled or down (no probe was performed).</summary>
    public DateTimeOffset? CheckedAt { get; set; }
    /// <summary>
    /// Short, secret-free reason for an unreachable, unknown, disabled or down status
    /// (e.g. "HTTP 401: credentials rejected", "timed out", "turned off for this gateway",
    /// "marked down until 14:05:00 UTC (trip 1 of 3): HTTP 529"); null when reachable.
    /// </summary>
    public string? Detail { get; set; }
}
