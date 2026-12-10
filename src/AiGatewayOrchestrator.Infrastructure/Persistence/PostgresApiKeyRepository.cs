using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace AiGatewayOrchestrator.Infrastructure.Persistence;

internal sealed class PostgresApiKeyRepository(GatewayDbContext context) : IApiKeyRepository
{
    public async Task<IReadOnlyList<ApiKey>> GetAllNewestFirstAsync(CancellationToken cancellationToken = default)
    {
        var entities = await context.ApiKeys
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        // Sorted in memory (a handful of rows) so every database provider orders the
        // DateTimeOffset the same way (SQLite cannot order it in SQL).
        return entities
            .OrderByDescending(e => e.CreatedAt)
            .ThenByDescending(e => e.Id)
            .Select(ApiKeyMapping.ToDomain)
            .ToList();
    }

    public async Task<ApiKey?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var entity = await context.ApiKeys
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

        return entity is null ? null : ApiKeyMapping.ToDomain(entity);
    }

    public async Task<ApiKey?> GetByHashAsync(string hash, CancellationToken cancellationToken = default)
    {
        var entity = await context.ApiKeys
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Hash == hash, cancellationToken);

        return entity is null ? null : ApiKeyMapping.ToDomain(entity);
    }

    public async Task AddAsync(ApiKey apiKey, CancellationToken cancellationToken = default)
    {
        context.ApiKeys.Add(ApiKeyMapping.ToEntity(apiKey));
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(ApiKey apiKey, CancellationToken cancellationToken = default)
    {
        var updated = await context.ApiKeys
            .Where(e => e.Id == apiKey.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(e => e.RevokedAt, apiKey.RevokedAt), cancellationToken);

        if (updated == 0)
            throw new ApiKeyNotFoundException(apiKey.Id);
    }

    public Task RecordUseAsync(Guid id, DateTimeOffset usedAt, CancellationToken cancellationToken = default) =>
        context.ApiKeys
            .Where(e => e.Id == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(e => e.LastUsedAt, usedAt), cancellationToken);
}
