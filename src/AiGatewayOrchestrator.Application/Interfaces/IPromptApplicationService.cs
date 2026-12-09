using AiGatewayOrchestrator.Application.DTOs;

namespace AiGatewayOrchestrator.Application.Interfaces;

public interface IPromptApplicationService
{
    Task<PromptResponse> SendAsync(SendPromptRequest request, CancellationToken cancellationToken = default);
}
