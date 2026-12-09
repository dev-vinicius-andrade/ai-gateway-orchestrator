using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Domain.Interfaces;

public interface IGatewayProvider
{
    /// <summary>The provider type this adapter serves, as gateway configurations name it
    /// (e.g. "api-key"); listed to callers when a configuration names an unsupported type.</summary>
    string ProviderType { get; }

    bool CanHandle(string providerType);
    Task<GatewayResponse> SendPromptAsync(GatewayPrompt prompt, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the models the gateway offers. With <paramref name="credentials"/> (a configured
    /// gateway's own credentials) the provider asks that gateway; without them it falls back
    /// to its credential-less default (static catalog or globally configured gateway).
    /// Failures surface as <see cref="Exceptions.GatewayProviderException"/>.
    /// </summary>
    Task<IReadOnlyList<ModelInfo>> ListModelsAsync(
        IReadOnlyDictionary<string, string>? credentials,
        CancellationToken cancellationToken = default);
}
