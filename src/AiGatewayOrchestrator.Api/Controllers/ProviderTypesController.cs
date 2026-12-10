using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace AiGatewayOrchestrator.Api.Controllers;

[ApiController]
[Route("api/provider-types")]
[Produces("application/json")]
public sealed class ProviderTypesController(IProviderTypePolicy providerTypePolicy) : ControllerBase
{
    /// <summary>Every registered provider type and whether the server configuration enables it.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ProviderTypeResponse>), StatusCodes.Status200OK)]
    public IActionResult GetAll() =>
        Ok(providerTypePolicy.All.Select(setting => (ProviderTypeResponse)setting).ToList());
}
