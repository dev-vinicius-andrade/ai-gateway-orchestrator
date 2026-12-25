using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Application.Interfaces;

/// <summary>Durable daily token totals per gateway and model.</summary>
public interface IGatewayUsageStore
{
    /// <summary>Adds the usage to its day's total atomically: concurrent calls never lose counts.</summary>
    Task AddAsync(GatewayUsage usage, CancellationToken cancellationToken = default);

    /// <summary>The daily totals of the period, one per day, gateway and model, in no particular order.</summary>
    Task<IReadOnlyList<GatewayUsage>> GetAsync(UsagePeriod period, CancellationToken cancellationToken = default);
}
