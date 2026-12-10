using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace AiGatewayOrchestrator.Infrastructure.Persistence;

/// <summary>
/// EF Core gateway health store. Reads are untracked; a save is one UPDATE statement, or an
/// INSERT for a gateway without a row yet, so it never conflicts with entities the scope's
/// context already tracks. Read-modify-save is serialized per gateway by the caller.
/// </summary>
internal sealed class PostgresGatewayHealthRepository(GatewayDbContext context) : IGatewayHealthRepository
{
    public async Task<IReadOnlyList<GatewayHealth>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var entities = await context.GatewayHealth.AsNoTracking().ToListAsync(cancellationToken);
        return entities.Select(GatewayHealthMapping.ToDomain).ToList();
    }

    public async Task<GatewayHealth> GetAsync(Guid gatewayId, CancellationToken cancellationToken = default)
    {
        var entity = await context.GatewayHealth
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.GatewayId == gatewayId, cancellationToken);

        return entity is null ? GatewayHealth.Healthy(gatewayId) : GatewayHealthMapping.ToDomain(entity);
    }

    public async Task SaveAsync(GatewayHealth health, CancellationToken cancellationToken = default)
    {
        var entity = GatewayHealthMapping.ToEntity(health);
        if (await UpdateAsync(entity, cancellationToken) > 0)
            return;

        context.GatewayHealth.Add(entity);
        await context.SaveChangesAsync(cancellationToken);
        context.Entry(entity).State = EntityState.Detached;
    }

    public Task DeleteAsync(Guid gatewayId, CancellationToken cancellationToken = default) =>
        context.GatewayHealth
            .Where(e => e.GatewayId == gatewayId)
            .ExecuteDeleteAsync(cancellationToken);

    private Task<int> UpdateAsync(GatewayHealthEntity entity, CancellationToken cancellationToken) =>
        context.GatewayHealth
            .Where(e => e.GatewayId == entity.GatewayId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(e => e.ConsecutiveFailures, entity.ConsecutiveFailures)
                    .SetProperty(e => e.TripCount, entity.TripCount)
                    .SetProperty(e => e.DownUntil, entity.DownUntil)
                    .SetProperty(e => e.LastTripAt, entity.LastTripAt)
                    .SetProperty(e => e.LastFailureAt, entity.LastFailureAt)
                    .SetProperty(e => e.LastFailureReason, entity.LastFailureReason)
                    .SetProperty(e => e.LastSuccessAt, entity.LastSuccessAt)
                    .SetProperty(e => e.Consecutive502, entity.Consecutive502)
                    .SetProperty(e => e.SessionGeneration, entity.SessionGeneration),
                cancellationToken);
}
