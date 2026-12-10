using AiGatewayOrchestrator.Api.Authentication;
using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Api.Controllers;

/// <summary>First-run setup: anonymous by design, it is how the first admin gets in.</summary>
[ApiController]
[Route("api/setup")]
[Produces("application/json")]
[AllowAnonymous]
public sealed class SetupController(ISetupApplicationService service, IOptions<AuthOptions> authOptions) : ControllerBase
{
    [HttpGet("status")]
    [ProducesResponseType(typeof(SetupStatusResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStatusAsync(CancellationToken cancellationToken)
    {
        var setupRequired = await service.IsSetupRequiredAsync(cancellationToken);
        return Ok(new SetupStatusResponse
        {
            SetupRequired = setupRequired,
            LegacyApiKeyConfigured = authOptions.Value.HasLegacyApiKey,
        });
    }

    /// <summary>Creates the admin and the first API key, and signs the admin in (sets the session cookie).</summary>
    [HttpPost]
    [EnableRateLimiting(GatewayAuthenticationDefaults.CredentialAttemptsRateLimit)]
    [ProducesResponseType(typeof(SetupResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> CompleteAsync([FromBody] SetupRequest request, CancellationToken cancellationToken)
    {
        var result = await service.CompleteSetupAsync(request, cancellationToken);
        await HttpContext.SignInAdminAsync(result.Session);
        return Ok((SetupResponse)result);
    }
}
