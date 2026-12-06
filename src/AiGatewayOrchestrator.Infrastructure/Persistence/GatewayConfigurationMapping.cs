using System.Text.Json;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Infrastructure.Persistence;

internal static class GatewayConfigurationMapping
{
    public static GatewayConfiguration ToDomain(this GatewayConfigurationEntity entity) =>
        GatewayConfiguration.Rehydrate(
            entity.Id,
            entity.Name,
            entity.ProviderType,
            Priority.From(entity.Priority),
            entity.ModelId,
            EffortLevel.From(entity.EffortLevel),
            entity.UltraMode,
            JsonSerializer.Deserialize<IReadOnlyDictionary<string, string>>(entity.CredentialsJson)
                ?? new Dictionary<string, string>(),
            entity.CreatedAt,
            entity.UpdatedAt);

    public static GatewayConfigurationEntity FromDomain(this GatewayConfiguration configuration) =>
        new()
        {
            Id = configuration.Id,
            Name = configuration.Name,
            ProviderType = configuration.ProviderType,
            Priority = configuration.Priority.Value,
            ModelId = configuration.ModelId,
            EffortLevel = configuration.EffortLevel.Value,
            UltraMode = configuration.UltraMode,
            CredentialsJson = JsonSerializer.Serialize(configuration.Credentials),
            CreatedAt = configuration.CreatedAt,
            UpdatedAt = configuration.UpdatedAt,
        };
}