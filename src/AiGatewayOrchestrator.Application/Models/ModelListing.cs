using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Application.Models;

/// <summary>Outcome of listing one source's models for the catalog: the models, or why there are none.</summary>
public sealed record ModelListing(IReadOnlyList<ModelInfoResponse> Models, string? Error)
{
    /// <summary>Keeps the provider's order and drops repeated ids (first one wins).</summary>
    public static ModelListing Listed(IEnumerable<ModelInfo> models) =>
        new(models.DistinctBy(model => model.Id).Select(model => (ModelInfoResponse)model).ToList(), null);

    public static ModelListing Failed(string error) => new([], error);
}
