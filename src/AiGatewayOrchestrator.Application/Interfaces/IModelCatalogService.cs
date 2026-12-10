using AiGatewayOrchestrator.Application.DTOs;

namespace AiGatewayOrchestrator.Application.Interfaces;

public interface IModelCatalogService
{
    /// <summary>
    /// Models of every saved gateway (priority order, enabled or not; <c>anthropic-subscription</c>
    /// gateways are covered by the trailing built-in group). Each gateway is listed in parallel with
    /// its own deadline; a failure fills that group's <c>error</c> and never fails the catalog.
    /// Served from the in-memory cache unless it expired, was invalidated or
    /// <paramref name="refresh"/> is true.
    /// </summary>
    Task<ModelCatalogResponse> GetCatalogAsync(bool refresh, CancellationToken cancellationToken = default);
}
