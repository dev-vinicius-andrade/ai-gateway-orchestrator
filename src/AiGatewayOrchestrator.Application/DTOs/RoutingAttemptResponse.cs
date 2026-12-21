using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.DTOs;

public sealed class RoutingAttemptResponse
{
    /// <summary>1-based position in the order the gateways were tried.</summary>
    public int Order { get; set; }
    public Guid GatewayId { get; set; }
    /// <summary>Gateway name at routing time.</summary>
    public string GatewayName { get; set; } = "";
    public string ProviderType { get; set; } = "";
    public bool Succeeded { get; set; }
    /// <summary>Secret-free reason, at most 500 characters; null when the attempt succeeded.</summary>
    public string? FailureMessage { get; set; }
    /// <summary>The model this attempt asked the gateway for; null when none was sent or the entry predates model recording.</summary>
    public string? ModelId { get; set; }

    public static explicit operator RoutingAttemptResponse(RoutingAttempt attempt) =>
        new()
        {
            Order = attempt.Order,
            GatewayId = attempt.GatewayId,
            GatewayName = attempt.GatewayName,
            ProviderType = attempt.ProviderType,
            Succeeded = attempt.Succeeded,
            FailureMessage = attempt.FailureMessage,
            ModelId = attempt.ModelId,
        };
}
