using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Application.Services.Relay;

/// <summary>
/// One (gateway, model) pair the router may try: a gateway is tried with its primary model first,
/// then with each fallback model in order (<see cref="GatewayConfiguration.Models"/>). When one of
/// its model mappings matches the client's requested model, the mapped model comes before them
/// (<see cref="GatewayConfiguration.ModelsFor"/>).
/// </summary>
internal sealed record GatewayModelCandidate(GatewayConfiguration Gateway, string ModelId, bool IsLastModel)
{
    /// <summary>
    /// The gateway's candidates in the order they are tried. <paramref name="requestedModel"/> is
    /// the model the client asked for; null (e.g. prompt routing) applies no model mapping.
    /// </summary>
    public static IReadOnlyList<GatewayModelCandidate> ListFor(GatewayConfiguration gateway, string? requestedModel = null)
    {
        var models = gateway.ModelsFor(requestedModel);
        var startsWithMapped = gateway.MappedModelFor(requestedModel) is not null;
        return
        [
            .. models.Select((modelId, index) => new GatewayModelCandidate(gateway, modelId, IsLastModel: index == models.Count - 1)
            {
                IsMapped = startsWithMapped && index == 0,
                HasAlternatives = models.Count > 1,
            }),
        ];
    }

    /// <summary>True when the model comes from a model mapping matching the client's requested model.</summary>
    public bool IsMapped { get; private init; }

    /// <summary>True when the gateway has several candidates, so names in messages also say which model was used.</summary>
    public bool HasAlternatives { get; private init; }

    /// <summary>The gateway name, followed by the model when the gateway has several.</summary>
    public string Label => HasAlternatives ? $"{Gateway.Name} ({ModelId})" : Gateway.Name;
}
