using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace AiGatewayOrchestrator.Api.Controllers;

[ApiController]
[Route("api/models")]
[Produces("application/json")]
public sealed class ModelsController(IGatewayConfigurationApplicationService service) : ControllerBase
{
    [HttpGet("{providerType}")]
    [ProducesResponseType(typeof(IReadOnlyList<ModelInfoResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListByProviderAsync(string providerType, CancellationToken cancellationToken)
    {
        var models = await service.ListModelsAsync(providerType, cancellationToken);
        return Ok(models);
    }
}