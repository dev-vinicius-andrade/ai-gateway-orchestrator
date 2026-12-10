using System.Security.Claims;
using AiGatewayOrchestrator.Application.Interfaces;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace AiGatewayOrchestrator.Api.Authentication;

/// <summary>
/// Session cookie behaviour for an API: every request re-checks that the admin still exists and
/// the password has not changed since sign-in (a reset or password change ends old sessions), and
/// failures are 401 / 403 ProblemDetails instead of redirects to a login page.
/// </summary>
internal sealed class AdminSessionCookieEvents(IAdminAuthApplicationService adminAuth) : CookieAuthenticationEvents
{
    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        if (await IsSessionCurrentAsync(context.Principal, context.HttpContext.RequestAborted))
            return;

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(context.Scheme.Name);
    }

    public override Task RedirectToLogin(RedirectContext<CookieAuthenticationOptions> context) =>
        AuthProblemResponses.WriteAsync(context.HttpContext, StatusCodes.Status401Unauthorized, "Unauthorized", AuthProblemResponses.SignInRequired);

    public override Task RedirectToAccessDenied(RedirectContext<CookieAuthenticationOptions> context) =>
        AuthProblemResponses.WriteAsync(context.HttpContext, StatusCodes.Status403Forbidden, "Forbidden", AuthProblemResponses.SessionRequired);

    private Task<bool> IsSessionCurrentAsync(ClaimsPrincipal? principal, CancellationToken cancellationToken) =>
        AdminSessionPrincipal.TryRead(principal) is { } session
            ? adminAuth.IsSessionCurrentAsync(session.AdminId, session.SessionStamp, cancellationToken)
            : Task.FromResult(false);
}
