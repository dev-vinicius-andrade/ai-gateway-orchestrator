using AiGatewayOrchestrator.Api.Authentication;
using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AiGatewayOrchestrator.Api.Controllers;

/// <summary>Managed API keys. Session only: an API key cannot mint or revoke keys.</summary>
[ApiController]
[Route("api/api-keys")]
[Produces("application/json")]
[Authorize(Policy = GatewayAuthenticationDefaults.AdminSessionPolicy)]
public sealed class ApiKeysController(IApiKeyApplicationService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ApiKeyResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAllAsync(CancellationToken cancellationToken) =>
        Ok(await service.GetAllAsync(cancellationToken));

    /// <summary>Creates a key; the response carries the full key, which is never available again.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(CreatedApiKeyResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateAsync([FromBody] CreateApiKeyRequest request, CancellationToken cancellationToken)
    {
        var created = await service.CreateAsync(request, cancellationToken);
        return Created($"/api/api-keys/{created.Id}", created);
    }

    /// <summary>Revokes a key (idempotent).</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RevokeAsync(Guid id, CancellationToken cancellationToken)
    {
        await service.RevokeAsync(id, cancellationToken);
        return NoContent();
    }
}
