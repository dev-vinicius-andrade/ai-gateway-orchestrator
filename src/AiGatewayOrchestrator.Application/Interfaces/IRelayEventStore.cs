using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.Interfaces;

/// <summary>Persists session timeline events and answers the timeline reads.</summary>
public interface IRelayEventStore
{
    Task AddRangeAsync(IReadOnlyList<RelayEvent> events, CancellationToken cancellationToken = default);

    /// <summary>Sessions by latest activity, newest first.</summary>
    Task<IReadOnlyList<RelaySessionSummary>> GetSessionsAsync(int limit, CancellationToken cancellationToken = default);

    /// <summary>The session's events oldest first; only those after <paramref name="after"/> when given.</summary>
    Task<IReadOnlyList<RelayEvent>> GetSessionEventsAsync(string sessionKey, DateTimeOffset? after, int limit, CancellationToken cancellationToken = default);

    /// <summary>The latest events across sessions, newest first; only those after <paramref name="after"/> when given.</summary>
    Task<IReadOnlyList<RelayEvent>> GetRecentAsync(DateTimeOffset? after, int limit, CancellationToken cancellationToken = default);

    /// <summary>Deletes every event that occurred before <paramref name="cutoff"/>; returns how many.</summary>
    Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default);
}
