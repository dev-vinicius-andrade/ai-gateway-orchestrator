using AiGatewayOrchestrator.Application.DTOs;

namespace AiGatewayOrchestrator.Application.Interfaces;

/// <summary>Reads the session timelines. Out-of-range limits throw <c>InvalidRelayEventQueryException</c>.</summary>
public interface ISessionTimelineService
{
    /// <summary>Sessions by latest activity, newest first. Limit 1-200, default 50.</summary>
    Task<IReadOnlyList<RelaySessionResponse>> GetSessionsAsync(int? limit, CancellationToken cancellationToken = default);

    /// <summary>One session's events, oldest first, optionally only after <paramref name="after"/>. Limit 1-1000, default 500.</summary>
    Task<IReadOnlyList<RelayEventResponse>> GetSessionEventsAsync(string sessionKey, DateTimeOffset? after, int? limit, CancellationToken cancellationToken = default);

    /// <summary>The latest events across sessions, newest first, optionally only after <paramref name="after"/>. Limit 1-500, default 200.</summary>
    Task<IReadOnlyList<RelayEventResponse>> GetRecentEventsAsync(DateTimeOffset? after, int? limit, CancellationToken cancellationToken = default);
}
