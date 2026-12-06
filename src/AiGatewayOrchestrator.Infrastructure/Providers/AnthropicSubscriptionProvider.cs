using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Infrastructure.Providers;

internal sealed class AnthropicSubscriptionProvider : IGatewayProvider
{
    private static readonly IReadOnlyList<ModelInfo> KnownModels =
    [
        new ModelInfo("claude-sonnet-4-5", "Claude Sonnet 4.5", SupportsUltraMode: false),
        new ModelInfo("claude-opus-4-5", "Claude Opus 4.5", SupportsUltraMode: true),
        new ModelInfo("claude-haiku-4-5", "Claude Haiku 4.5", SupportsUltraMode: false),
    ];

    public bool CanHandle(string providerType) =>
        string.Equals(providerType, "anthropic-subscription", StringComparison.OrdinalIgnoreCase);

    public Task<GatewayResponse> SendPromptAsync(GatewayPrompt prompt, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("Anthropic subscription provider not yet implemented — requires OAuth flow");

    public Task<IReadOnlyList<ModelInfo>> ListModelsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(KnownModels);
}