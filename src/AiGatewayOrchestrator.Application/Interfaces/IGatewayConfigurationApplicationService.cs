using AiGatewayOrchestrator.Application.DTOs;

namespace AiGatewayOrchestrator.Application.Interfaces;

public interface IGatewayConfigurationApplicationService
{
    Task<GatewayConfigurationResponse> CreateAsync(CreateGatewayConfigurationRequest request, CancellationToken cancellationToken = default);
    Task<GatewayConfigurationResponse> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<GatewayConfigurationResponse>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<GatewayConfigurationResponse> UpdateAsync(Guid id, UpdateGatewayConfigurationRequest request, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
    /// <summary>Credential-less catalog of a provider type (static list or default gateway).</summary>
    Task<IReadOnlyList<ModelInfoResponse>> ListModelsAsync(string providerType, CancellationToken cancellationToken = default);

    /// <summary>Models as seen by a configured gateway with its own stored credentials.</summary>
    Task<IReadOnlyList<ModelInfoResponse>> ListGatewayModelsAsync(Guid id, CancellationToken cancellationToken = default);
}