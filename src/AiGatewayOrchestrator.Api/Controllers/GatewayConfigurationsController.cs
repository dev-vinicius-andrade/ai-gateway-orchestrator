using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace AiGatewayOrchestrator.Api.Controllers;

[ApiController]
[Route("api/gateway-configurations")]
[Produces("application/json")]
public sealed class GatewayConfigurationsController(
    IGatewayConfigurationApplicationService service,
    IGatewayRoutingStatusService routingStatusService,
    IGatewayCompatibilityService compatibilityService) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType(typeof(GatewayConfigurationResponse), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateAsync(
        [FromBody] CreateGatewayConfigurationRequest request,
        CancellationToken cancellationToken)
    {
        var response = await service.CreateAsync(request, cancellationToken);
        return Created($"/api/gateway-configurations/{response.Id}", response);
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<GatewayConfigurationResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAllAsync(CancellationToken cancellationToken)
    {
        var responses = await service.GetAllAsync(cancellationToken);
        return Ok(responses);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(GatewayConfigurationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var response = await service.GetByIdAsync(id, cancellationToken);
        return Ok(response);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(GatewayConfigurationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateAsync(
        Guid id,
        [FromBody] UpdateGatewayConfigurationRequest request,
        CancellationToken cancellationToken)
    {
        var response = await service.UpdateAsync(id, request, cancellationToken);
        return Ok(response);
    }

    /// <summary>Turns one gateway on or off without touching its other settings.</summary>
    [HttpPatch("{id:guid}/enabled")]
    [ProducesResponseType(typeof(GatewayConfigurationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SetEnabledAsync(
        Guid id,
        [FromBody] SetGatewayEnabledRequest request,
        CancellationToken cancellationToken)
    {
        // [Required] guarantees a value here: a missing "enabled" is answered with 400 before this runs.
        var response = await service.SetEnabledAsync(id, request.Enabled!.Value, cancellationToken);
        return Ok(response);
    }

    /// <summary>Clears the gateway's circuit breaker: a gateway marked down is routable again at once.</summary>
    [HttpPost("{id:guid}/health/reset")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ResetHealthAsync(Guid id, CancellationToken cancellationToken)
    {
        await service.ResetHealthAsync(id, cancellationToken);
        return NoContent();
    }

    [HttpGet("{id:guid}/status")]
    [ProducesResponseType(typeof(GatewayRoutingStatusResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetRoutingStatusAsync(Guid id, CancellationToken cancellationToken)
    {
        var response = await routingStatusService.GetStatusAsync(id, cancellationToken);
        return Ok(response);
    }

    [HttpGet("{id:guid}/models")]
    [ProducesResponseType(typeof(IReadOnlyList<ModelInfoResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status502BadGateway)]
    public async Task<IActionResult> ListModelsAsync(Guid id, CancellationToken cancellationToken)
    {
        var models = await service.ListGatewayModelsAsync(id, cancellationToken);
        return Ok(models);
    }

    /// <summary>Runs the protocol checks with the gateway's stored credentials and says whether Claude Code can use it.</summary>
    [HttpPost("{id:guid}/compatibility")]
    [ProducesResponseType(typeof(GatewayCompatibilityResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CheckCompatibilityAsync(Guid id, CancellationToken cancellationToken)
    {
        var response = await compatibilityService.CheckAsync(id, cancellationToken);
        return Ok(response);
    }

    /// <summary>Creates an anthropic-api-key copy of an api-key gateway for Claude Code.</summary>
    [HttpPost("{id:guid}/claude-code-copy")]
    [ProducesResponseType(typeof(GatewayConfigurationResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CreateClaudeCodeCopyAsync(Guid id, CancellationToken cancellationToken)
    {
        var response = await service.CreateClaudeCodeCopyAsync(id, cancellationToken);
        return Created($"/api/gateway-configurations/{response.Id}", response);
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await service.DeleteAsync(id, cancellationToken);
        return NoContent();
    }
}