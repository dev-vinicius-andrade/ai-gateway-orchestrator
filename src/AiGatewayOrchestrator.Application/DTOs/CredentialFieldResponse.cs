using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.DTOs;

/// <summary>One credential a provider type reads, for the gateway form (never carries a stored value).</summary>
public sealed class CredentialFieldResponse
{
    public string Key { get; set; } = "";
    public bool Required { get; set; }

    /// <summary>True when the value is a secret: write-only, never returned once saved.</summary>
    public bool Secret { get; set; }

    public string Example { get; set; } = "";
    public string Description { get; set; } = "";

    public static implicit operator CredentialFieldResponse(CredentialField field) =>
        new()
        {
            Key = field.Key,
            Required = field.Required,
            Secret = field.Secret,
            Example = field.Example,
            Description = field.Description,
        };
}
