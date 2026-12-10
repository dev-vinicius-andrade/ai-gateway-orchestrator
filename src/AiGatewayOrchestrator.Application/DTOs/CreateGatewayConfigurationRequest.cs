namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class CreateGatewayConfigurationRequest
{
    public string Name { get; set; } = "";
    public string ProviderType { get; set; } = "";
    public int Priority { get; set; }
    public string ModelId { get; set; } = "";
    public string EffortLevel { get; set; } = "medium";
    public bool UltraMode { get; set; }

    /// <summary>The per-gateway switch; omitted or null creates an enabled gateway.</summary>
    public bool? Enabled { get; set; }
    public Dictionary<string, string> Credentials { get; set; } = new();
}