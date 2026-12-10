using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Domain.Interfaces;

/// <summary>
/// Stores one <see cref="GatewayHealth"/> row per gateway, created on the first save and removed
/// together with the gateway. Callers serialize read-modify-save per gateway themselves.
/// </summary>
public interface IGatewayHealthRepository
{
    /// <summary>Every stored row; gateways without one are healthy.</summary>
    Task<IReadOnlyList<GatewayHealth>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>The gateway's row, or <see cref="GatewayHealth.Healthy"/> when none is stored.</summary>
    Task<GatewayHealth> GetAsync(Guid gatewayId, CancellationToken cancellationToken = default);

    /// <summary>Inserts or replaces the gateway's row.</summary>
    Task SaveAsync(GatewayHealth health, CancellationToken cancellationToken = default);

    /// <summary>Removes the gateway's row (no-op when none is stored), so it is healthy again.</summary>
    Task DeleteAsync(Guid gatewayId, CancellationToken cancellationToken = default);
}
