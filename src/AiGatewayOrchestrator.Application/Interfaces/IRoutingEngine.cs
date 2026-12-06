using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.Interfaces;

public interface IRoutingEngine
{
    Task<GatewayResponse> RouteAsync(GatewayPrompt prompt, CancellationToken cancellationToken = default);
}