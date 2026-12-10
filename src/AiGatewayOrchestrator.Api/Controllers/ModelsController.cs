using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace AiGatewayOrchestrator.Api.Controllers;

[ApiController]
[Route("api/models")]
[Produces("application/json")]
public sealed class ModelsController(
    IGatewayConfigurationApplicationService service,
    IModelCatalogService catalogService) : ControllerBase
{
    /// <summary>
    /// Every model known from every saved gateway plus the built-in Claude list. Always 200: a
    /// gateway that fails or times out gets an <c>error</c> in its group. Cached in memory;
    /// <c>refresh=true</c> rebuilds it. The literal segment wins over <c>{providerType}</c>.
    /// </summary>
    [HttpGet("catalog")]
    [ProducesResponseType(typeof(ModelCatalogResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> CatalogAsync([FromQuery] bool refresh, CancellationToken cancellationToken)
    {
        var catalog = await catalogService.GetCatalogAsync(refresh, cancellationToken);
        return Ok(catalog);
    }

    [HttpGet("{providerType}")]
    [ProducesResponseType(typeof(IReadOnlyList<ModelInfoResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListByProviderAsync(string providerType, CancellationToken cancellationToken)
    {
        var models = await service.ListModelsAsync(providerType, cancellationToken);
        return Ok(models);
    }

    /// <summary>
    /// Lists models with credentials that are not saved (the gateway form). With <c>gatewayId</c>
    /// that gateway's stored credentials are the base and the non-blank <c>credentials</c> override them.
    /// </summary>
    [HttpPost("{providerType}/preview")]
    [ProducesResponseType(typeof(IReadOnlyList<ModelInfoResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status502BadGateway)]
    public async Task<IActionResult> PreviewAsync(
        string providerType,
        [FromBody] PreviewModelsRequest request,
        CancellationToken cancellationToken)
    {
        var models = await service.PreviewModelsAsync(providerType, request, cancellationToken);
        return Ok(models);
    }
}
