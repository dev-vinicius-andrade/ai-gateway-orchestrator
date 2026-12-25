namespace AiGatewayOrchestrator.Infrastructure.Persistence;

internal sealed class GatewayConfigurationEntity
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string ProviderType { get; set; } = "";
    public int Priority { get; set; }
    public string ModelId { get; set; } = "";

    /// <summary>The ordered fallback models (PostgreSQL <c>text[]</c>); empty for rows written before fallbacks existed.</summary>
    public List<string> FallbackModelIds { get; set; } = [];

    /// <summary>The ordered model mappings as a JSON array (<c>jsonb</c> column <c>ModelMappings</c>); <c>[]</c> for rows written before mappings existed.</summary>
    public string ModelMappingsJson { get; set; } = "[]";
    public string EffortLevel { get; set; } = "";
    public bool UltraMode { get; set; }
    public bool Enabled { get; set; } = true;
    public string CredentialsJson { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}