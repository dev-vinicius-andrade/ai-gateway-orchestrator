namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class CreateGatewayConfigurationRequest
{
    public string Name { get; set; } = "";
    public string ProviderType { get; set; } = "";
    public int Priority { get; set; }
    public string ModelId { get; set; } = "";

    /// <summary>Models tried in order on this gateway after <see cref="ModelId"/> failed with a
    /// model-specific error; omitted or null means none.</summary>
    public List<string>? FallbackModelIds { get; set; }

    /// <summary>Ordered rules replacing a client-requested model on the Messages relay (first match wins);
    /// omitted or null means none.</summary>
    public List<ModelMappingRequest>? ModelMappings { get; set; }
    public string EffortLevel { get; set; } = "medium";
    public bool UltraMode { get; set; }

    /// <summary>The per-gateway switch; omitted or null creates an enabled gateway.</summary>
    public bool? Enabled { get; set; }
    public Dictionary<string, string> Credentials { get; set; } = new();
}