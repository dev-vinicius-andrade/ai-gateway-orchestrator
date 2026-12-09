using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.Interfaces;

public interface IRoutingEngine
{
    Task<RoutingResult> RouteAsync(GatewayPrompt prompt, CancellationToken cancellationToken = default);
}
