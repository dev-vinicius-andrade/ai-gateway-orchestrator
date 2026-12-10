using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Application.DTOs;

/// <summary>A key just created: the <see cref="ApiKeyResponse"/> fields plus the full <see cref="Key"/>, returned this once only.</summary>
public sealed class CreatedApiKeyResponse
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Prefix { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastUsedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string Key { get; set; } = "";

    public static CreatedApiKeyResponse From(ApiKey apiKey, string key) =>
        new()
        {
            Id = apiKey.Id,
            Name = apiKey.Name,
            Prefix = apiKey.Prefix,
            CreatedAt = apiKey.CreatedAt,
            LastUsedAt = apiKey.LastUsedAt,
            RevokedAt = apiKey.RevokedAt,
            Key = key,
        };
}
