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
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public static explicit operator GatewayConfigurationResponse(GatewayConfiguration entity) =>
        new()
        {
            Id = entity.Id,
            Name = entity.Name,
            ProviderType = entity.ProviderType,
            Priority = entity.Priority.Value,
            ModelId = entity.ModelId,
            EffortLevel = entity.EffortLevel.Value,
            UltraMode = entity.UltraMode,
            CreatedAt = entity.CreatedAt,
            UpdatedAt = entity.UpdatedAt,
        };
}