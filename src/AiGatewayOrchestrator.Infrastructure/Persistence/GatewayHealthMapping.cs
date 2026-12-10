using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Infrastructure.Persistence;

internal static class GatewayHealthMapping
{
    public static GatewayHealthEntity ToEntity(GatewayHealth health) =>
        new()
        {
            GatewayId = health.GatewayId,
            ConsecutiveFailures = health.ConsecutiveFailures,
            TripCount = health.TripCount,
            DownUntil = health.DownUntil?.ToUniversalTime(),
            LastTripAt = health.LastTripAt?.ToUniversalTime(),
            LastFailureAt = health.LastFailureAt?.ToUniversalTime(),
            LastFailureReason = health.LastFailureReason,
            LastSuccessAt = health.LastSuccessAt?.ToUniversalTime(),
            Consecutive502 = health.Consecutive502,
            SessionGeneration = health.SessionGeneration,
        };

    public static GatewayHealth ToDomain(GatewayHealthEntity entity) =>
        GatewayHealth.Rehydrate(
            entity.GatewayId,
            entity.ConsecutiveFailures,
            entity.TripCount,
            entity.DownUntil,
            entity.LastTripAt,
            entity.LastFailureAt,
            entity.LastFailureReason,
            entity.LastSuccessAt,
            entity.Consecutive502,
            entity.SessionGeneration);
}
