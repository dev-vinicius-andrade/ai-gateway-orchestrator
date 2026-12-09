using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Microsoft.AspNetCore.Mvc;

namespace AiGatewayOrchestrator.Api.Controllers;

[ApiController]
[Route("api/routing-history")]
[Produces("application/json")]
public sealed class RoutingHistoryController(IRoutingHistoryService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<RoutingHistoryEntryResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetRecentAsync(
        [FromQuery] int limit = RoutingHistoryLimit.DefaultValue,
        CancellationToken cancellationToken = default)
    {
        var entries = await service.GetRecentAsync(limit, cancellationToken);
        return Ok(entries);
    }
}
