using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Api.Tests;

/// <summary>Database-free routing history store for the API test host: newest first, no retention.</summary>
public sealed class InMemoryRoutingHistoryStore : IRoutingHistoryStore
{
    private readonly Lock _gate = new();
    private readonly List<RoutingHistoryEntry> _entries = [];

    public IReadOnlyList<RoutingHistoryEntry> Entries
    {
        get
        {
            lock (_gate)
                return [.. _entries];
        }
    }

    /// <summary>The limit of the last read, to assert what the API asked for.</summary>
    public RoutingHistoryLimit? LastLimit { get; private set; }

    /// <summary>When set, <see cref="AddAsync"/> throws, to simulate an unavailable store.</summary>
    public bool FailWrites { get; set; }

    public Task AddAsync(RoutingHistoryEntry entry, CancellationToken cancellationToken = default)
    {
        if (FailWrites)
            throw new InvalidOperationException("history store unavailable");

        lock (_gate)
            _entries.Add(entry);

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<RoutingHistoryEntry>> GetRecentAsync(RoutingHistoryLimit limit, CancellationToken cancellationToken = default)
    {
        LastLimit = limit;
        lock (_gate)
            return Task.FromResult<IReadOnlyList<RoutingHistoryEntry>>(
                [.. _entries.OrderByDescending(e => e.OccurredAt).Take(limit.Value)]);
    }
}
