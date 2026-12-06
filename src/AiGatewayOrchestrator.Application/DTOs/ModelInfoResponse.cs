using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class ModelInfoResponse
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public bool SupportsUltraMode { get; set; }

    public static implicit operator ModelInfoResponse(ModelInfo info) =>
        new()
        {
            Id = info.Id,
            Name = info.Name,
            SupportsUltraMode = info.SupportsUltraMode,
        };
}