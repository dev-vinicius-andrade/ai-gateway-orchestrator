using AiGatewayOrchestrator.Application.DTOs;

namespace AiGatewayOrchestrator.Application.Interfaces;

public interface IGatewayCompatibilityService
{
    /// <summary>
    /// Runs the protocol checks against a gateway and says whether Claude Code can use it.
    /// Throws <c>GatewayNotFoundException</c> when the gateway does not exist.
    /// </summary>
    Task<GatewayCompatibilityResponse> CheckAsync(Guid gatewayId, CancellationToken cancellationToken = default);
}
