using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Records;
using Microsoft.EntityFrameworkCore;

namespace AiGatewayOrchestrator.Infrastructure.Persistence;

/// <summary>
/// EF Core session timeline store. Events order by time, then by their time-ordered id, so two
/// events of the same instant keep the order they were recorded in. Reads are untracked.
/// </summary>
internal sealed class PostgresRelayEventStore(GatewayDbContext context) : IRelayEventStore
{
    public async Task AddRangeAsync(IReadOnlyList<RelayEvent> events, CancellationToken cancellationToken = default)
    {
        var entities = events.Select(RelayEventMapping.ToEntity).ToList();
        context.RelayEvents.AddRange(entities);
        await context.SaveChangesAsync(cancellationToken);
        DetachAll(entities);
    }

    public async Task<IReadOnlyList<RelaySessionSummary>> GetSessionsAsync(int limit, CancellationToken cancellationToken = default)
    {
        var totals = await SessionTotalsAsync(limit, cancellationToken);
        var keys = totals.Select(total => total.SessionKey).ToList();
        var lastGateways = await LastGatewayNamesAsync(keys, cancellationToken);
        var lastPreviews = await LastPromptPreviewsAsync(keys, cancellationToken);

        return totals
            .Select(total => total.ToSummary(lastGateways.GetValueOrDefault(total.SessionKey), lastPreviews.GetValueOrDefault(total.SessionKey)))
            .ToList();
    }

    public async Task<IReadOnlyList<RelayEvent>> GetSessionEventsAsync(
        string sessionKey,
        DateTimeOffset? after,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var entities = await After(after)
            .Where(e => e.SessionKey == sessionKey)
            .OrderBy(e => e.OccurredAt)
            .ThenBy(e => e.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return entities.Select(RelayEventMapping.ToDomain).ToList();
    }

    public async Task<IReadOnlyList<RelayEvent>> GetRecentAsync(DateTimeOffset? after, int limit, CancellationToken cancellationToken = default)
    {
        var entities = await After(after)
            .OrderByDescending(e => e.OccurredAt)
            .ThenByDescending(e => e.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return entities.Select(RelayEventMapping.ToDomain).ToList();
    }

    public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default)
    {
        var utcCutoff = cutoff.UtcDateTime;
        return context.RelayEvents
            .Where(e => e.OccurredAt < utcCutoff)
            .ExecuteDeleteAsync(cancellationToken);
    }

    private IQueryable<RelayEventEntity> After(DateTimeOffset? after)
    {
        var events = context.RelayEvents.AsNoTracking();
        if (after is not { } since)
            return events;

        var utcSince = since.UtcDateTime;
        return events.Where(e => e.OccurredAt > utcSince);
    }

    // Anonymous projection: EF translates ordering by its members (not by constructor arguments).
    private async Task<List<SessionTotals>> SessionTotalsAsync(int limit, CancellationToken cancellationToken)
    {
        var rows = await context.RelayEvents
            .AsNoTracking()
            .GroupBy(e => e.SessionKey)
            .Select(session => new
            {
                session.Key,
                FirstSeenAt = session.Min(e => e.OccurredAt),
                LastActivityAt = session.Max(e => e.OccurredAt),
                Requests = session.Count(e => e.Kind == RelayEventKinds.RequestStarted),
                FailedRequests = session.Count(e => e.Kind == RelayEventKinds.RequestFailed),
                Switches = session.Count(e => e.Kind == RelayEventKinds.GatewaySwitched),
                Takeovers = session.Count(e => e.Kind == RelayEventKinds.Takeover),
            })
            .OrderByDescending(total => total.LastActivityAt)
            .ThenBy(total => total.Key)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new SessionTotals(row.Key, row.FirstSeenAt, row.LastActivityAt, row.Requests, row.FailedRequests, row.Switches, row.Takeovers))
            .ToList();
    }

    // Per session, the gateway named by its latest event that names one.
    private async Task<Dictionary<string, string>> LastGatewayNamesAsync(IReadOnlyList<string> sessionKeys, CancellationToken cancellationToken)
    {
        var rows = await context.RelayEvents
            .AsNoTracking()
            .Where(e => sessionKeys.Contains(e.SessionKey) && e.GatewayName != null)
            .GroupBy(e => e.SessionKey)
            .Select(session => session
                .OrderByDescending(e => e.OccurredAt)
                .ThenByDescending(e => e.Id)
                .Select(e => new SessionValue(e.SessionKey, e.GatewayName!))
                .First())
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(row => row.SessionKey, row => row.Value);
    }

    // Per session, the prompt preview of its latest request that stored one.
    private async Task<Dictionary<string, string>> LastPromptPreviewsAsync(IReadOnlyList<string> sessionKeys, CancellationToken cancellationToken)
    {
        var rows = await context.RelayEvents
            .AsNoTracking()
            .Where(e => sessionKeys.Contains(e.SessionKey) && e.PromptPreview != null)
            .GroupBy(e => e.SessionKey)
            .Select(session => session
                .OrderByDescending(e => e.OccurredAt)
                .ThenByDescending(e => e.Id)
                .Select(e => new SessionValue(e.SessionKey, e.PromptPreview!))
                .First())
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(row => row.SessionKey, row => row.Value);
    }

    private void DetachAll(IEnumerable<RelayEventEntity> entities)
    {
        foreach (var entity in entities)
            context.Entry(entity).State = EntityState.Detached;
    }

    private sealed record SessionValue(string SessionKey, string Value);

    private sealed record SessionTotals(
        string SessionKey,
        DateTime FirstSeenAt,
        DateTime LastActivityAt,
        int Requests,
        int FailedRequests,
        int Switches,
        int Takeovers)
    {
        public RelaySessionSummary ToSummary(string? lastGatewayName, string? lastPromptPreview) =>
            new(
                SessionKey,
                RelayEventMapping.ToUtc(FirstSeenAt),
                RelayEventMapping.ToUtc(LastActivityAt),
                Requests,
                FailedRequests,
                Switches,
                Takeovers,
                lastGatewayName,
                lastPromptPreview);
    }
}
