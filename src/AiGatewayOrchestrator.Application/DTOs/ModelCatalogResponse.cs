namespace AiGatewayOrchestrator.Application.DTOs;

/// <summary>
/// Every model known to the server: one group per saved non-subscription gateway in priority
/// order, then the built-in Claude list. Answer of <c>GET /api/models/catalog</c>.
/// </summary>
public sealed class ModelCatalogResponse
{
    public IReadOnlyList<ModelCatalogGroupResponse> Groups { get; init; } = [];

    /// <summary>When the catalog was built (a cached catalog keeps its original time).</summary>
    public DateTimeOffset FetchedAt { get; init; }
}
