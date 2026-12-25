using System.Text.Json;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Infrastructure.Persistence;

/// <summary>
/// Maps between the domain aggregate and its storage row. Credentials are encrypted on the
/// way in and decrypted on the way out by the injected <see cref="GatewayCredentialsProtector"/>.
/// The model mappings JSON uses its own storage shape, so renaming domain members never breaks
/// rows already written.
/// </summary>
internal sealed class GatewayConfigurationMapping(GatewayCredentialsProtector credentialsProtector)
{
    public GatewayConfiguration ToDomain(GatewayConfigurationEntity entity) =>
        GatewayConfiguration.Rehydrate(
            entity.Id,
            entity.Name,
            entity.ProviderType,
            Priority.From(entity.Priority),
            entity.ModelId,
            EffortLevel.From(entity.EffortLevel),
            entity.UltraMode,
            credentialsProtector.Unprotect(entity.Id, entity.CredentialsJson),
            entity.CreatedAt,
            entity.UpdatedAt,
            entity.Enabled,
            entity.FallbackModelIds,
            ReadModelMappings(entity.ModelMappingsJson));

    public GatewayConfigurationEntity ToEntity(GatewayConfiguration configuration) =>
        new()
        {
            Id = configuration.Id,
            Name = configuration.Name,
            ProviderType = configuration.ProviderType,
            Priority = configuration.Priority.Value,
            ModelId = configuration.ModelId,
            FallbackModelIds = [.. configuration.FallbackModelIds],
            ModelMappingsJson = WriteModelMappings(configuration.ModelMappings),
            EffortLevel = configuration.EffortLevel.Value,
            UltraMode = configuration.UltraMode,
            Enabled = configuration.Enabled,
            CredentialsJson = ProtectCredentials(configuration),
            CreatedAt = configuration.CreatedAt,
            UpdatedAt = configuration.UpdatedAt,
        };

    public string ProtectCredentials(GatewayConfiguration configuration) =>
        credentialsProtector.Protect(configuration.Credentials);

    public static string WriteModelMappings(IEnumerable<ModelMapping> mappings) =>
        JsonSerializer.Serialize(mappings.Select(mapping => new StoredModelMapping(mapping.Match, mapping.ModelId)));

    private static IEnumerable<ModelMapping> ReadModelMappings(string json) =>
        (JsonSerializer.Deserialize<List<StoredModelMapping>>(json) ?? [])
            .Select(stored => new ModelMapping(stored.Match, stored.ModelId));

    private sealed record StoredModelMapping(string Match, string ModelId);
}
