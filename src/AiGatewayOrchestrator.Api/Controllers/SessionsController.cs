using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace AiGatewayOrchestrator.Api.Controllers;

/// <summary>The client sessions seen by the Messages relay and their timelines.</summary>
[ApiController]
[Route("api/sessions")]
[Produces("application/json")]
public sealed class SessionsController(ISessionTimelineService service) : ControllerBase
{
    /// <summary>Sessions by latest activity, newest first.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<RelaySessionResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetSessionsAsync(
        [FromQuery] int? limit = null,
        CancellationToken cancellationToken = default)
    {
        var sessions = await service.GetSessionsAsync(limit, cancellationToken);
        return Ok(sessions);
    }

    /// <summary>One session's events, oldest first; <c>after</c> returns only newer ones (for polling).</summary>
    [HttpGet("{sessionKey}/events")]
    [ProducesResponseType(typeof(IReadOnlyList<RelayEventResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetSessionEventsAsync(
        string sessionKey,
        [FromQuery] DateTimeOffset? after = null,
        [FromQuery] int? limit = null,
        CancellationToken cancellationToken = default)
    {
        var events = await service.GetSessionEventsAsync(sessionKey, after, limit, cancellationToken);
        return Ok(events);
    }
}
