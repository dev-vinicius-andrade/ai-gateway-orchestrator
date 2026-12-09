using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace AiGatewayOrchestrator.Api.Controllers;

[ApiController]
[Route("api/prompts")]
[Produces("application/json")]
public sealed class PromptsController(IPromptApplicationService service) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType(typeof(PromptResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status502BadGateway)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> SendAsync([FromBody] SendPromptRequest request, CancellationToken cancellationToken)
    {
        var response = await service.SendAsync(request, cancellationToken);
        return Ok(response);
    }
}
