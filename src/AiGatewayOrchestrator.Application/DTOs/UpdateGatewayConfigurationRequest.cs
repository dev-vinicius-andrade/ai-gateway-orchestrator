namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class UpdateGatewayConfigurationRequest
{
    public string? Name { get; set; }
    public int? Priority { get; set; }
    public string? ModelId { get; set; }

    /// <summary>The ordered fallback models: omitted or null keeps the stored list, an empty list clears it.
    /// Checked against the resulting primary model, so one request can promote a fallback to primary.</summary>
    public List<string>? FallbackModelIds { get; set; }

    /// <summary>The ordered model mappings: omitted or null keeps the stored list, an empty list clears it.</summary>
    public List<ModelMappingRequest>? ModelMappings { get; set; }
    public string? EffortLevel { get; set; }
    public bool? UltraMode { get; set; }

    /// <summary>The per-gateway switch; omitted or null keeps the stored value.</summary>
    public bool? Enabled { get; set; }

    /// <summary>Per key: a non-blank value sets or replaces that key, a blank value keeps the stored one.
    /// Omitted or empty keeps every stored credential.</summary>
    public Dictionary<string, string>? Credentials { get; set; }

    /// <summary>Keys to delete, applied before <see cref="Credentials"/>.</summary>
    public List<string>? RemoveCredentialKeys { get; set; }
}