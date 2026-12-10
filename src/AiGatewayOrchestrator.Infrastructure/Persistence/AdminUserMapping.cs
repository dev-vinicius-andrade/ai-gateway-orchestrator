using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Infrastructure.Persistence;

internal static class AdminUserMapping
{
    public static AdminUserEntity ToEntity(AdminUser admin) =>
        new()
        {
            Id = admin.Id,
            Username = admin.Username.Value,
            NormalizedUsername = admin.Username.Normalized,
            PasswordHash = admin.PasswordHash,
            CreatedAt = admin.CreatedAt,
            PasswordChangedAt = admin.PasswordChangedAt,
        };

    public static AdminUser ToDomain(AdminUserEntity entity) =>
        AdminUser.Rehydrate(
            entity.Id,
            AdminUsername.From(entity.Username),
            entity.PasswordHash,
            entity.CreatedAt,
            entity.PasswordChangedAt);
}
