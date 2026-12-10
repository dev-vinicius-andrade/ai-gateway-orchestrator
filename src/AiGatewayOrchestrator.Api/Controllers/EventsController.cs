using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace AiGatewayOrchestrator.Api.Controllers;

/// <summary>Session timeline events across all sessions (the dashboard's activity feed).</summary>
[ApiController]
[Route("api/events")]
[Produces("application/json")]
public sealed class EventsController(ISessionTimelineService service) : ControllerBase
{
    /// <summary>The latest events across sessions, newest first; <c>after</c> returns only newer ones (for polling).</summary>
    [HttpGet("recent")]
    [ProducesResponseType(typeof(IReadOnlyList<RelayEventResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetRecentAsync(
        [FromQuery] DateTimeOffset? after = null,
        [FromQuery] int? limit = null,
        CancellationToken cancellationToken = default)
    {
        var events = await service.GetRecentEventsAsync(after, limit, cancellationToken);
        return Ok(events);
    }
}
