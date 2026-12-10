using AiGatewayOrchestrator.Api.Authentication;
using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AiGatewayOrchestrator.Api.Controllers;

/// <summary>Admin session: sign-in, sign-out, current admin and password change. Not callable with an API key.</summary>
[ApiController]
[Route("api/auth")]
[Produces("application/json")]
[Authorize(Policy = GatewayAuthenticationDefaults.AdminSessionPolicy)]
public sealed class AuthController(IAdminAuthApplicationService service) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(GatewayAuthenticationDefaults.CredentialAttemptsRateLimit)]
    [ProducesResponseType(typeof(AdminResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> LoginAsync([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        var session = await service.LoginAsync(request, cancellationToken);
        await HttpContext.SignInAdminAsync(session);
        return Ok((AdminResponse)session);
    }

    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> LogoutAsync()
    {
        await HttpContext.SignOutAsync(GatewayAuthenticationDefaults.SessionScheme);
        return NoContent();
    }

    [HttpGet("me")]
    [ProducesResponseType(typeof(AdminResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public IActionResult GetCurrentAdmin() => Ok((AdminResponse)AdminSessionPrincipal.Read(User));

    /// <summary>Changes the password; this session stays signed in, every other session ends.</summary>
    [HttpPut("password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ChangePasswordAsync([FromBody] ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var current = AdminSessionPrincipal.Read(User);
        var session = await service.ChangePasswordAsync(current.AdminId, request, cancellationToken);
        await HttpContext.SignInAdminAsync(session);
        return NoContent();
    }
}
