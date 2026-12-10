using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Infrastructure.Persistence;

internal static class ApiKeyMapping
{
    public static ApiKeyEntity ToEntity(ApiKey apiKey) =>
        new()
        {
            Id = apiKey.Id,
            Name = apiKey.Name,
            Prefix = apiKey.Prefix,
            Hash = apiKey.Hash,
            CreatedAt = apiKey.CreatedAt,
            LastUsedAt = apiKey.LastUsedAt,
            RevokedAt = apiKey.RevokedAt,
        };

    public static ApiKey ToDomain(ApiKeyEntity entity) =>
        ApiKey.Rehydrate(
            entity.Id,
            entity.Name,
            entity.Prefix,
            entity.Hash,
            entity.CreatedAt,
            entity.LastUsedAt,
            entity.RevokedAt);
}
