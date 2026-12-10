using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Application.DTOs;

/// <summary>A managed API key as listed: never the key itself nor its hash.</summary>
public sealed class ApiKeyResponse
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";

    /// <summary>The first characters of the key's secret part, for recognising it (<c>aigw_{prefix}…</c>).</summary>
    public string Prefix { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastUsedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }

    public static implicit operator ApiKeyResponse(ApiKey apiKey) =>
        new()
        {
            Id = apiKey.Id,
            Name = apiKey.Name,
            Prefix = apiKey.Prefix,
            CreatedAt = apiKey.CreatedAt,
            LastUsedAt = apiKey.LastUsedAt,
            RevokedAt = apiKey.RevokedAt,
        };
}
