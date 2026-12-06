namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class UpdateGatewayConfigurationRequest
{
    public string? Name { get; set; }
    public int? Priority { get; set; }
    public string? ModelId { get; set; }
    public string? EffortLevel { get; set; }
    public bool? UltraMode { get; set; }
    public Dictionary<string, string>? Credentials { get; set; }
}