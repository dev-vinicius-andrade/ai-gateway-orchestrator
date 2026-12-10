using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Domain.Exceptions;

namespace AiGatewayOrchestrator.Application.Services.Sessions;

public sealed class SessionTimelineService(IRelayEventStore store) : ISessionTimelineService
{
    private static readonly QueryLimit SessionsLimit = new(Default: 50, Max: 200);
    private static readonly QueryLimit SessionEventsLimit = new(Default: 500, Max: 1000);
    private static readonly QueryLimit RecentEventsLimit = new(Default: 200, Max: 500);

    public async Task<IReadOnlyList<RelaySessionResponse>> GetSessionsAsync(int? limit, CancellationToken cancellationToken = default)
    {
        var sessions = await store.GetSessionsAsync(SessionsLimit.Resolve(limit), cancellationToken);
        return sessions.Select(session => (RelaySessionResponse)session).ToList();
    }

    public async Task<IReadOnlyList<RelayEventResponse>> GetSessionEventsAsync(
        string sessionKey,
        DateTimeOffset? after,
        int? limit,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sessionKey))
            throw InvalidRelayEventQueryException.BlankSessionKey();

        var events = await store.GetSessionEventsAsync(sessionKey, after, SessionEventsLimit.Resolve(limit), cancellationToken);
        return events.Select(relayEvent => (RelayEventResponse)relayEvent).ToList();
    }

    public async Task<IReadOnlyList<RelayEventResponse>> GetRecentEventsAsync(DateTimeOffset? after, int? limit, CancellationToken cancellationToken = default)
    {
        var events = await store.GetRecentAsync(after, RecentEventsLimit.Resolve(limit), cancellationToken);
        return events.Select(relayEvent => (RelayEventResponse)relayEvent).ToList();
    }

    private sealed record QueryLimit(int Default, int Max)
    {
        private const int Min = 1;

        public int Resolve(int? requested)
        {
            var value = requested ?? Default;
            return value is >= Min && value <= Max ? value : throw InvalidRelayEventQueryException.LimitOutOfRange(value, Min, Max);
        }
    }
}
