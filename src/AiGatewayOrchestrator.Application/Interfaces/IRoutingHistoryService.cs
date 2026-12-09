using AiGatewayOrchestrator.Application.DTOs;

namespace AiGatewayOrchestrator.Application.Interfaces;

public interface IRoutingHistoryService
{
    /// <summary>The newest routed prompts first; <paramref name="limit"/> must be 1 to 200.</summary>
    /// <exception cref="Domain.Exceptions.InvalidRoutingHistoryLimitException">The limit is out of range.</exception>
    Task<IReadOnlyList<RoutingHistoryEntryResponse>> GetRecentAsync(int limit, CancellationToken cancellationToken = default);
}
