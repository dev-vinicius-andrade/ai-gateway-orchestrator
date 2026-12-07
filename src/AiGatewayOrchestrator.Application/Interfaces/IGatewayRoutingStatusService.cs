using AiGatewayOrchestrator.Application.DTOs;

namespace AiGatewayOrchestrator.Application.Interfaces;

public interface IGatewayRoutingStatusService
{
    Task<GatewayRoutingStatusResponse> GetStatusAsync(Guid gatewayId, CancellationToken cancellationToken = default);
}
