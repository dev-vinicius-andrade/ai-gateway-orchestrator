using System.Collections.Concurrent;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Interfaces;

namespace AiGatewayOrchestrator.Api.Tests;

/// <summary>Database-free gateway health rows for the API test host.</summary>
public sealed class InMemoryGatewayHealthRepository : IGatewayHealthRepository
{
    private readonly ConcurrentDictionary<Guid, GatewayHealth> _rows = new();

    public void Put(GatewayHealth health) => _rows[health.GatewayId] = health;

    public GatewayHealth Of(Guid gatewayId) => _rows.TryGetValue(gatewayId, out var stored) ? stored : GatewayHealth.Healthy(gatewayId);

    public bool Has(Guid gatewayId) => _rows.ContainsKey(gatewayId);

    public Task<IReadOnlyList<GatewayHealth>> GetAllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<GatewayHealth>>([.. _rows.Values]);

    public Task<GatewayHealth> GetAsync(Guid gatewayId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Of(gatewayId));

    public Task SaveAsync(GatewayHealth health, CancellationToken cancellationToken = default)
    {
        _rows[health.GatewayId] = health;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(Guid gatewayId, CancellationToken cancellationToken = default)
    {
        _rows.TryRemove(gatewayId, out _);
        return Task.CompletedTask;
    }
}
