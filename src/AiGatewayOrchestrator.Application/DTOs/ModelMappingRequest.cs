using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class ModelMappingRequest
{
    /// <summary>Text looked for (ignoring case) in the model a client asks for.</summary>
    public string? Match { get; set; }

    /// <summary>The model used instead when <see cref="Match"/> is found.</summary>
    public string? ModelId { get; set; }

    /// <summary>Missing values become blank, which the domain refuses.</summary>
    public static explicit operator ModelMapping(ModelMappingRequest? request) =>
        new(request?.Match ?? "", request?.ModelId ?? "");
}
