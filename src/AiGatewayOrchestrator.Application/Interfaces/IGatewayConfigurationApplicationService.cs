using AiGatewayOrchestrator.Application.DTOs;

namespace AiGatewayOrchestrator.Application.Interfaces;

public interface IGatewayConfigurationApplicationService
{
    Task<GatewayConfigurationResponse> CreateAsync(CreateGatewayConfigurationRequest request, CancellationToken cancellationToken = default);
    Task<GatewayConfigurationResponse> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<GatewayConfigurationResponse>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<GatewayConfigurationResponse> UpdateAsync(Guid id, UpdateGatewayConfigurationRequest request, CancellationToken cancellationToken = default);
    /// <summary>Turns one gateway on or off (the per-gateway switch). Throws <c>GatewayNotFoundException</c> for an unknown id.</summary>
    Task<GatewayConfigurationResponse> SetEnabledAsync(Guid id, bool enabled, CancellationToken cancellationToken = default);

    /// <summary>Clears the gateway's circuit breaker, so a down gateway is routable again at once. Throws <c>GatewayNotFoundException</c> for an unknown id.</summary>
    Task ResetHealthAsync(Guid id, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
    /// <summary>Credential-less catalog of a provider type (static list or default gateway).</summary>
    Task<IReadOnlyList<ModelInfoResponse>> ListModelsAsync(string providerType, CancellationToken cancellationToken = default);

    /// <summary>Models as seen by a configured gateway with its own stored credentials.</summary>
    Task<IReadOnlyList<ModelInfoResponse>> ListGatewayModelsAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Models a provider type offers with credentials that are not saved (the gateway form). With
    /// <see cref="PreviewModelsRequest.GatewayId"/> that gateway's stored credentials are the base and
    /// the non-blank request credentials override them per key. <c>anthropic-subscription</c> always
    /// answers with the built-in catalog. Throws <c>NoGatewayProviderFoundException</c> for an unknown
    /// provider type, <c>GatewayNotFoundException</c> for an unknown gateway,
    /// <c>InvalidGatewayConfigurationException</c> when the gateway has another provider type or a
    /// required credential is missing, and <c>GatewayProviderException</c> when the provider fails.
    /// </summary>
    Task<IReadOnlyList<ModelInfoResponse>> PreviewModelsAsync(
        string providerType,
        PreviewModelsRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates an <c>anthropic-api-key</c> copy of an <c>api-key</c> gateway (same model, effort,
    /// ultra mode, <c>baseUrl</c> and <c>apiKey</c>, copied server-side), named
    /// "{name} (Claude Code)" and placed last in priority, so the /v1/messages relay can use a
    /// service that speaks the Anthropic format. Throws <c>GatewayNotFoundException</c> for an
    /// unknown id and <c>InvalidGatewayConfigurationException</c> for any other source type.
    /// </summary>
    Task<GatewayConfigurationResponse> CreateClaudeCodeCopyAsync(Guid id, CancellationToken cancellationToken = default);
}