using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.Models;

/// <summary>
/// A timeline event before it is recorded: the recorder adds the call, the id and the time.
/// <see cref="Detail"/> must be credential-free; <see cref="PromptPreview"/> is never logged.
/// </summary>
public sealed record RelayEventDraft(string Kind)
{
    public Guid? GatewayId { get; init; }
    public string? GatewayName { get; init; }
    public string? Detail { get; init; }
    public string? Model { get; init; }
    public int? InputTokens { get; init; }
    public int? OutputTokens { get; init; }
    public string? PromptPreview { get; init; }

    public static RelayEventDraft About(string kind, GatewayConfiguration gateway) =>
        new(kind) { GatewayId = gateway.Id, GatewayName = gateway.Name };

    public RelayEvent ToEvent(RelayCallContext call, DateTimeOffset occurredAt) =>
        RelayEvent.Create(
            call.SessionKey,
            call.RequestId,
            occurredAt,
            Kind,
            GatewayId,
            GatewayName,
            Detail,
            Model,
            InputTokens,
            OutputTokens,
            PromptPreview);
}
