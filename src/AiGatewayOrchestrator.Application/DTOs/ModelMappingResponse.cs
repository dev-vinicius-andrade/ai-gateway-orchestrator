using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class ModelMappingResponse
{
    /// <summary>Text looked for (ignoring case) in the model a client asks for.</summary>
    public string Match { get; set; } = "";

    /// <summary>The model used instead when <see cref="Match"/> is found.</summary>
    public string ModelId { get; set; } = "";

    public static implicit operator ModelMappingResponse(ModelMapping mapping) =>
        new() { Match = mapping.Match, ModelId = mapping.ModelId };
}
