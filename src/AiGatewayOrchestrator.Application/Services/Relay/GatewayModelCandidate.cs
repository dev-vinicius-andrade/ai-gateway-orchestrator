using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Application.Services.Relay;

/// <summary>
/// One (gateway, model) pair the router may try: a gateway is tried with its primary model first,
/// then with each fallback model in order (<see cref="GatewayConfiguration.Models"/>).
/// </summary>
internal sealed record GatewayModelCandidate(GatewayConfiguration Gateway, string ModelId, bool IsLastModel)
{
    /// <summary>The gateway's candidates in the order they are tried.</summary>
    public static IReadOnlyList<GatewayModelCandidate> ListFor(GatewayConfiguration gateway)
    {
        var models = gateway.Models;
        return [.. models.Select((modelId, index) => new GatewayModelCandidate(gateway, modelId, IsLastModel: index == models.Count - 1))];
    }

    /// <summary>True when the gateway has fallback models, so names in messages also say which model was used.</summary>
    public bool HasFallbacks => Gateway.FallbackModelIds.Count > 0;

    /// <summary>The gateway name, followed by the model when the gateway has several.</summary>
    public string Label => HasFallbacks ? $"{Gateway.Name} ({ModelId})" : Gateway.Name;
}
