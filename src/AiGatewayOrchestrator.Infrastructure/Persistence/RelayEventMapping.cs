using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Infrastructure.Persistence;

internal static class RelayEventMapping
{
    public static RelayEventEntity ToEntity(RelayEvent relayEvent) =>
        new()
        {
            Id = relayEvent.Id,
            SessionKey = relayEvent.SessionKey,
            RequestId = relayEvent.RequestId,
            OccurredAt = relayEvent.OccurredAt.UtcDateTime,
            Kind = relayEvent.Kind,
            GatewayId = relayEvent.GatewayId,
            GatewayName = relayEvent.GatewayName,
            Detail = relayEvent.Detail,
            Model = relayEvent.Model,
            InputTokens = relayEvent.InputTokens,
            OutputTokens = relayEvent.OutputTokens,
            PromptPreview = relayEvent.PromptPreview,
        };

    public static RelayEvent ToDomain(RelayEventEntity entity) =>
        new(
            entity.Id,
            entity.SessionKey,
            entity.RequestId,
            ToUtc(entity.OccurredAt),
            entity.Kind,
            entity.GatewayId,
            entity.GatewayName,
            entity.Detail,
            entity.Model,
            entity.InputTokens,
            entity.OutputTokens,
            entity.PromptPreview);

    public static DateTimeOffset ToUtc(DateTime stored) =>
        new(DateTime.SpecifyKind(stored, DateTimeKind.Utc));
}
