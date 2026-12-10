using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.DTOs;

/// <summary>One session timeline event.</summary>
public sealed class RelayEventResponse
{
    public Guid Id { get; set; }

    /// <summary>The client session the event belongs to (links the dashboard feed to the session page).</summary>
    public string SessionKey { get; set; } = "";

    /// <summary>The relayed call the event belongs to; equals that call's routing history entry id.</summary>
    public Guid RequestId { get; set; }

    /// <summary>UTC; pass the newest one seen as <c>after</c> to poll for newer events.</summary>
    public DateTimeOffset OccurredAt { get; set; }

    /// <summary>See the README for the kinds (request-started, attempt-failed, gateway-switched, takeover, ...).</summary>
    public string Kind { get; set; } = "";

    public Guid? GatewayId { get; set; }
    public string? GatewayName { get; set; }
    public string? Detail { get; set; }
    public string? Model { get; set; }
    public int? InputTokens { get; set; }
    public int? OutputTokens { get; set; }
    public string? PromptPreview { get; set; }

    public static explicit operator RelayEventResponse(RelayEvent relayEvent) =>
        new()
        {
            Id = relayEvent.Id,
            SessionKey = relayEvent.SessionKey,
            RequestId = relayEvent.RequestId,
            OccurredAt = relayEvent.OccurredAt.ToUniversalTime(),
            Kind = relayEvent.Kind,
            GatewayId = relayEvent.GatewayId,
            GatewayName = relayEvent.GatewayName,
            Detail = relayEvent.Detail,
            Model = relayEvent.Model,
            InputTokens = relayEvent.InputTokens,
            OutputTokens = relayEvent.OutputTokens,
            PromptPreview = relayEvent.PromptPreview,
        };
}
