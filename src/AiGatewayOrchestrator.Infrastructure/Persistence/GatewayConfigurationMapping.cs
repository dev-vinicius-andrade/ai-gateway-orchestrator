using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Infrastructure.Persistence;

/// <summary>
/// Maps between the domain aggregate and its storage row. Credentials are encrypted on the
/// way in and decrypted on the way out by the injected <see cref="GatewayCredentialsProtector"/>.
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
            entity.FallbackModelIds);

    public GatewayConfigurationEntity ToEntity(GatewayConfiguration configuration) =>
        new()
        {
            Id = configuration.Id,
            Name = configuration.Name,
            ProviderType = configuration.ProviderType,
            Priority = configuration.Priority.Value,
            ModelId = configuration.ModelId,
            FallbackModelIds = [.. configuration.FallbackModelIds],
            EffortLevel = configuration.EffortLevel.Value,
            UltraMode = configuration.UltraMode,
            Enabled = configuration.Enabled,
            CredentialsJson = ProtectCredentials(configuration),
            CreatedAt = configuration.CreatedAt,
            UpdatedAt = configuration.UpdatedAt,
        };

    public string ProtectCredentials(GatewayConfiguration configuration) =>
        credentialsProtector.Protect(configuration.Credentials);
}
