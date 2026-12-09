using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Application.Services;

public sealed class RoutingHistoryService(IRoutingHistoryStore store) : IRoutingHistoryService
{
    public async Task<IReadOnlyList<RoutingHistoryEntryResponse>> GetRecentAsync(int limit, CancellationToken cancellationToken = default)
    {
        var validLimit = RoutingHistoryLimit.From(limit);
        var entries = await store.GetRecentAsync(validLimit, cancellationToken);
        return entries.Select(entry => (RoutingHistoryEntryResponse)entry).ToList();
    }
}
