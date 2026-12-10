using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class GatewayConfigurationResponse
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string ProviderType { get; set; } = "";
    public int Priority { get; set; }
    public string ModelId { get; set; } = "";
    public string EffortLevel { get; set; } = "";
    public bool UltraMode { get; set; }

    /// <summary>The per-gateway switch.</summary>
    public bool Enabled { get; set; }

    /// <summary>False when the server configuration (<c>Gateways:EnabledProviderTypes</c>) disables this
    /// gateway's provider type. The gateway is active only when both flags are true.</summary>
    public bool ProviderTypeEnabled { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Maps a configuration; <paramref name="providerTypeEnabled"/> comes from the server configuration, not the entity.</summary>
    public static GatewayConfigurationResponse From(GatewayConfiguration entity, bool providerTypeEnabled) =>
        new()
        {
            Id = entity.Id,
            Name = entity.Name,
            ProviderType = entity.ProviderType,
            Priority = entity.Priority.Value,
            ModelId = entity.ModelId,
            EffortLevel = entity.EffortLevel.Value,
            UltraMode = entity.UltraMode,
            Enabled = entity.Enabled,
            ProviderTypeEnabled = providerTypeEnabled,
            CreatedAt = entity.CreatedAt,
            UpdatedAt = entity.UpdatedAt,
        };
}