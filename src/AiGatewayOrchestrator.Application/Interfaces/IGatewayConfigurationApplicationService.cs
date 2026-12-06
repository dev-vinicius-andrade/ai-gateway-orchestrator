using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.Interfaces;

public interface IGatewayConfigurationApplicationService
{
    Task<GatewayConfigurationResponse> CreateAsync(CreateGatewayConfigurationRequest request, CancellationToken cancellationToken = default);
    Task<GatewayConfigurationResponse> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<GatewayConfigurationResponse>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<GatewayConfigurationResponse> UpdateAsync(Guid id, UpdateGatewayConfigurationRequest request, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ModelInfoResponse>> ListModelsAsync(string providerType, CancellationToken cancellationToken = default);
}