namespace AiGatewayOrchestrator.Infrastructure.Persistence;

/// <summary>Storage row of a managed API key: never the key itself, only its SHA-256 hash (unique) and display prefix.</summary>
internal sealed class ApiKeyEntity
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Prefix { get; set; } = "";
    public string Hash { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastUsedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}
