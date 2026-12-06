using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Domain.Interfaces;

public interface IGatewayProvider
{
    bool CanHandle(string providerType);
    Task<GatewayResponse> SendPromptAsync(GatewayPrompt prompt, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ModelInfo>> ListModelsAsync(CancellationToken cancellationToken = default);
}