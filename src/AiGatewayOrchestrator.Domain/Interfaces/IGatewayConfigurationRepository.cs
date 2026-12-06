using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Domain.Interfaces;

public interface IGatewayConfigurationRepository
{
    Task<GatewayConfiguration?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<GatewayConfiguration>> GetAllOrderedByPriorityAsync(CancellationToken cancellationToken = default);
    Task<GatewayConfiguration> AddAsync(GatewayConfiguration configuration, CancellationToken cancellationToken = default);
    Task UpdateAsync(GatewayConfiguration configuration, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}