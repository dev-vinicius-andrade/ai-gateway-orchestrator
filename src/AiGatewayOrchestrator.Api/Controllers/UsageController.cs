using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Microsoft.AspNetCore.Mvc;

namespace AiGatewayOrchestrator.Api.Controllers;

[ApiController]
[Route("api/usage")]
[Produces("application/json")]
public sealed class UsageController(IUsageService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(UsageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetAsync(
        [FromQuery] int? days = null,
        CancellationToken cancellationToken = default)
    {
        // Nullable so an empty "?days=" binds to null and falls back to the default.
        var usage = await service.GetAsync(days ?? UsagePeriod.DefaultDays, cancellationToken);
        return Ok(usage);
    }
}
