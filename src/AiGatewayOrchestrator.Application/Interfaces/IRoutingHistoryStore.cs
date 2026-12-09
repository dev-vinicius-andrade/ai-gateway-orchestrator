using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Application.Interfaces;

/// <summary>Persists routing history entries and reads them back newest first.</summary>
public interface IRoutingHistoryStore
{
    /// <summary>Stores the entry and applies the store's retention policy.</summary>
    Task AddAsync(RoutingHistoryEntry entry, CancellationToken cancellationToken = default);

    /// <summary>The newest entries first, attempts in the order they were tried.</summary>
    Task<IReadOnlyList<RoutingHistoryEntry>> GetRecentAsync(RoutingHistoryLimit limit, CancellationToken cancellationToken = default);
}
