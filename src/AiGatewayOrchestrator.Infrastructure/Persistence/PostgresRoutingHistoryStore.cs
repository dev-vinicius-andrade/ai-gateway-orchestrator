using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Persistence;

/// <summary>
/// EF Core routing history store. After each insert it deletes every entry beyond the newest
/// <see cref="RoutingHistoryOptions.MaxEntries"/> with one set-based DELETE: concurrent
/// prunes may target the same rows, and a row already deleted by another request is simply
/// not counted, so pruning never fails on a race.
/// </summary>
internal sealed class PostgresRoutingHistoryStore(
    GatewayDbContext context,
    IOptions<RoutingHistoryOptions> options) : IRoutingHistoryStore
{
    public async Task AddAsync(RoutingHistoryEntry entry, CancellationToken cancellationToken = default)
    {
        context.RoutingHistoryEntries.Add(RoutingHistoryMapping.ToEntity(entry));
        await context.SaveChangesAsync(cancellationToken);
        await PruneBeyondRetentionAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RoutingHistoryEntry>> GetRecentAsync(
        RoutingHistoryLimit limit,
        CancellationToken cancellationToken = default)
    {
        var entities = await NewestFirst()
            .AsNoTracking()
            .Take(limit.Value)
            .ToListAsync(cancellationToken);

        return entities.Select(RoutingHistoryMapping.ToDomain).ToList();
    }

    private Task<int> PruneBeyondRetentionAsync(CancellationToken cancellationToken) =>
        NewestFirst()
            .Skip(options.Value.MaxEntries)
            .ExecuteDeleteAsync(cancellationToken);

    private IOrderedQueryable<RoutingHistoryEntryEntity> NewestFirst() =>
        context.RoutingHistoryEntries
            .OrderByDescending(e => e.OccurredAt)
            .ThenByDescending(e => e.Id);
}
