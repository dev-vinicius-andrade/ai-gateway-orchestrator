using System.Collections.Concurrent;
using AiGatewayOrchestrator.Application.Configuration;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Application.Services.Health;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace AiGatewayOrchestrator.Application.Tests.Services.Health;

/// <summary>
/// Gateway health rows in memory. <see cref="YieldBetweenReadAndWrite"/> makes every read
/// return before the caller saves, so a missing per-gateway lock shows up as lost increments.
/// </summary>
internal sealed class InMemoryGatewayHealthRepository : IGatewayHealthRepository
{
    private readonly ConcurrentDictionary<Guid, GatewayHealth> _rows = new();

    public bool YieldBetweenReadAndWrite { get; init; }

    public IReadOnlyCollection<GatewayHealth> Rows => [.. _rows.Values];

    public void Put(GatewayHealth health) => _rows[health.GatewayId] = health;

    public Task<IReadOnlyList<GatewayHealth>> GetAllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<GatewayHealth>>([.. _rows.Values]);

    public async Task<GatewayHealth> GetAsync(Guid gatewayId, CancellationToken cancellationToken = default)
    {
        var health = _rows.TryGetValue(gatewayId, out var stored) ? stored : GatewayHealth.Healthy(gatewayId);
        if (YieldBetweenReadAndWrite)
            await Task.Yield();

        return health;
    }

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

    public GatewayHealth Of(Guid gatewayId) => _rows.TryGetValue(gatewayId, out var stored) ? stored : GatewayHealth.Healthy(gatewayId);
}

/// <summary>Records every timeline event (thread-safe), stamped with the given clock.</summary>
internal sealed class RecordingEventRecorder(TimeProvider? timeProvider = null) : IRelayEventRecorder
{
    private readonly Lock _gate = new();
    private readonly List<RelayEvent> _events = [];
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public IReadOnlyList<RelayEvent> Events
    {
        get
        {
            using var scope = _gate.EnterScope();
            return [.. _events];
        }
    }

    public IEnumerable<string> Kinds => Events.Select(relayEvent => relayEvent.Kind);

    public IEnumerable<RelayEvent> OfKind(string kind) => Events.Where(relayEvent => relayEvent.Kind == kind);

    public void Record(RelayCallContext call, RelayEventDraft draft)
    {
        using var scope = _gate.EnterScope();
        _events.Add(draft.ToEvent(call, _timeProvider.GetUtcNow()));
    }
}

internal static class TestHealthTrackers
{
    /// <summary>A tracker that sees every gateway up and ignores reports.</summary>
    public static IGatewayHealthTracker AllUp()
    {
        var tracker = Substitute.For<IGatewayHealthTracker>();
        tracker.GetBoardAsync(Arg.Any<CancellationToken>()).Returns(_ => GatewayHealthBoard.Empty(DateTimeOffset.UtcNow));
        tracker.MaxTrips.Returns(3);
        return tracker;
    }

    /// <summary>The real tracker over in-memory rows.</summary>
    public static GatewayHealthTracker Create(
        IGatewayHealthRepository repository,
        IGatewayConfigurationRepository configurations,
        IRelayEventRecorder recorder,
        TimeProvider timeProvider,
        GatewayHealthOptions? options = null,
        IModelCatalogCache? catalogCache = null,
        GatewayHealthLocks? locks = null) =>
        new(
            repository,
            configurations,
            catalogCache ?? Substitute.For<IModelCatalogCache>(),
            recorder,
            locks ?? new GatewayHealthLocks(),
            Options.Create(options ?? new GatewayHealthOptions()),
            timeProvider,
            NullLogger<GatewayHealthTracker>.Instance);
}
