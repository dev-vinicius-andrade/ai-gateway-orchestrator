using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.Services;

public sealed class PromptApplicationService(IRoutingEngine routingEngine) : IPromptApplicationService
{
    public async Task<PromptResponse> SendAsync(SendPromptRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var prompt = (GatewayPrompt)request;
        var response = await routingEngine.RouteAsync(prompt, cancellationToken);
        return (PromptResponse)response;
    }
}
