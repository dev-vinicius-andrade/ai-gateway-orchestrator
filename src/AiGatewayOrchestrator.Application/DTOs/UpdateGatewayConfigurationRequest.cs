namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class UpdateGatewayConfigurationRequest
{
    public string? Name { get; set; }
    public int? Priority { get; set; }
    public string? ModelId { get; set; }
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