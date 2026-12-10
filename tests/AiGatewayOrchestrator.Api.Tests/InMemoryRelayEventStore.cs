using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Api.Tests;

/// <summary>Database-free session timeline store for the API test host (same ordering as the EF store).</summary>
public sealed class InMemoryRelayEventStore : IRelayEventStore
{
    private readonly Lock _gate = new();
    private readonly List<RelayEvent> _events = [];

    public IReadOnlyList<RelayEvent> Events
    {
        get
        {
            lock (_gate)
                return [.. _events.OrderBy(e => e.OccurredAt).ThenBy(e => e.Id)];
        }
    }

    public void Add(params RelayEvent[] events)
    {
        lock (_gate)
            _events.AddRange(events);
    }

    /// <summary>Waits until an event matching <paramref name="match"/> was written (the writer runs in the background).</summary>
    public async Task<RelayEvent> WaitForAsync(Func<RelayEvent, bool> match, TimeSpan? timeout = null)
    {
        using var deadline = new CancellationTokenSource(timeout ?? TimeSpan.FromSeconds(10));
        while (true)
        {
            if (Events.FirstOrDefault(match) is { } found)
                return found;

            await Task.Delay(TimeSpan.FromMilliseconds(20), deadline.Token);
        }
    }

    public Task AddRangeAsync(IReadOnlyList<RelayEvent> events, CancellationToken cancellationToken = default)
    {
        Add([.. events]);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<RelaySessionSummary>> GetSessionsAsync(int limit, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RelaySessionSummary>>(
            [.. Events
                .GroupBy(e => e.SessionKey)
                .Select(Summarize)
                .OrderByDescending(session => session.LastActivityAt)
                .Take(limit)]);

    public Task<IReadOnlyList<RelayEvent>> GetSessionEventsAsync(string sessionKey, DateTimeOffset? after, int limit, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RelayEvent>>(
            [.. Events.Where(e => e.SessionKey == sessionKey && (after is null || e.OccurredAt > after)).Take(limit)]);

    public Task<IReadOnlyList<RelayEvent>> GetRecentAsync(DateTimeOffset? after, int limit, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RelayEvent>>(
            [.. Events.Where(e => after is null || e.OccurredAt > after).Reverse().Take(limit)]);

    public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default)
    {
        lock (_gate)
            return Task.FromResult(_events.RemoveAll(e => e.OccurredAt < cutoff));
    }

    private static RelaySessionSummary Summarize(IGrouping<string, RelayEvent> session) =>
        new(
            session.Key,
            session.Min(e => e.OccurredAt),
            session.Max(e => e.OccurredAt),
            session.Count(e => e.Kind == RelayEventKinds.RequestStarted),
            session.Count(e => e.Kind == RelayEventKinds.RequestFailed),
            session.Count(e => e.Kind == RelayEventKinds.GatewaySwitched),
            session.Count(e => e.Kind == RelayEventKinds.Takeover),
            session.LastOrDefault(e => e.GatewayName is not null)?.GatewayName,
            session.LastOrDefault(e => e.PromptPreview is not null)?.PromptPreview);
}
