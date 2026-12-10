using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Application.Models;

/// <summary>What a session cookie carries about the signed-in admin; <see cref="SessionStamp"/> ties it to the current password.</summary>
public sealed record AdminSession(Guid AdminId, string Username, long SessionStamp)
{
    public static AdminSession From(AdminUser admin) =>
        new(admin.Id, admin.Username.Value, admin.SessionStamp);
}
