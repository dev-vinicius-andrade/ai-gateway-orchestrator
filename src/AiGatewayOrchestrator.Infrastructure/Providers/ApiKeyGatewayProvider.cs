using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Infrastructure.Providers;

internal sealed class ApiKeyGatewayProvider : IGatewayProvider
{
    public bool CanHandle(string providerType) =>
        string.Equals(providerType, "api-key", StringComparison.OrdinalIgnoreCase);

    public Task<GatewayResponse> SendPromptAsync(GatewayPrompt prompt, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("API key provider not yet implemented — requires HTTP client integration");

    public Task<IReadOnlyList<ModelInfo>> ListModelsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ModelInfo>>([]);
}