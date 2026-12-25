using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Api.Tests;

/// <summary>Database-free usage store for the API test host: keeps every increment as a row of its own.</summary>
public sealed class InMemoryGatewayUsageStore : IGatewayUsageStore
{
    private readonly Lock _gate = new();
    private readonly List<GatewayUsage> _usage = [];
    private int _failedWrites;

    /// <summary>The period of the last read, to assert what the API asked for.</summary>
    public UsagePeriod? LastPeriod { get; private set; }

    /// <summary>When set, <see cref="AddAsync"/> throws, to simulate an unavailable store.</summary>
    public bool FailWrites { get; set; }

    public int FailedWrites => Volatile.Read(ref _failedWrites);

    public int Count
    {
        get
        {
            lock (_gate)
                return _usage.Count;
        }
    }

    public Task AddAsync(GatewayUsage usage, CancellationToken cancellationToken = default)
    {
        if (FailWrites)
        {
            Interlocked.Increment(ref _failedWrites);
            throw new InvalidOperationException("usage store unavailable");
        }

        lock (_gate)
            _usage.Add(usage);

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<GatewayUsage>> GetAsync(UsagePeriod period, CancellationToken cancellationToken = default)
    {
        LastPeriod = period;
        lock (_gate)
            return Task.FromResult<IReadOnlyList<GatewayUsage>>(
                [.. _usage.Where(usage => usage.Day >= period.From && usage.Day <= period.To)]);
    }
}
