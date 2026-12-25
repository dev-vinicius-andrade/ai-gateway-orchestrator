using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace AiGatewayOrchestrator.Infrastructure.Persistence;

internal sealed class PostgresGatewayConfigurationRepository(
    GatewayDbContext context,
    GatewayConfigurationMapping mapping) : IGatewayConfigurationRepository
{
    public async Task<GatewayConfiguration?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var entity = await context.GatewayConfigurations
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

        return entity is null ? null : mapping.ToDomain(entity);
    }

    public async Task<IReadOnlyList<GatewayConfiguration>> GetAllOrderedByPriorityAsync(CancellationToken cancellationToken = default)
    {
        var entities = await context.GatewayConfigurations
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        // Same-priority gateways need a stable order: oldest first, then by id. Sorted in
        // memory (the table holds a handful of rows) so every database provider orders the
        // DateTimeOffset tie-breaker the same way.
        return entities
            .OrderBy(e => e.Priority)
            .ThenBy(e => e.CreatedAt)
            .ThenBy(e => e.Id)
            .Select(mapping.ToDomain)
            .ToList();
    }

    public async Task<GatewayConfiguration> AddAsync(GatewayConfiguration configuration, CancellationToken cancellationToken = default)
    {
        var entity = mapping.ToEntity(configuration);
        context.GatewayConfigurations.Add(entity);
        await context.SaveChangesAsync(cancellationToken);

        return configuration;
    }

    public async Task UpdateAsync(GatewayConfiguration configuration, CancellationToken cancellationToken = default)
    {
        var entity = await context.GatewayConfigurations
            .FirstOrDefaultAsync(e => e.Id == configuration.Id, cancellationToken)
            ?? throw new GatewayNotFoundException(configuration.Id);

        entity.Name = configuration.Name;
        entity.ProviderType = configuration.ProviderType;
        entity.Priority = configuration.Priority.Value;
        entity.ModelId = configuration.ModelId;
        entity.FallbackModelIds = [.. configuration.FallbackModelIds];
        entity.ModelMappingsJson = GatewayConfigurationMapping.WriteModelMappings(configuration.ModelMappings);
        entity.EffortLevel = configuration.EffortLevel.Value;
        entity.UltraMode = configuration.UltraMode;
        entity.Enabled = configuration.Enabled;
        entity.CredentialsJson = mapping.ProtectCredentials(configuration);
        entity.UpdatedAt = configuration.UpdatedAt;

        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var entity = await context.GatewayConfigurations
            .FirstOrDefaultAsync(e => e.Id == id, cancellationToken)
            ?? throw new GatewayNotFoundException(id);

        context.GatewayConfigurations.Remove(entity);
        await context.SaveChangesAsync(cancellationToken);
    }
}