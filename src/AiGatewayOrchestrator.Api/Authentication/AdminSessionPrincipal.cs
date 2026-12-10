using System.Globalization;
using System.Security.Claims;
using AiGatewayOrchestrator.Application.Models;
using Microsoft.AspNetCore.Authentication;

namespace AiGatewayOrchestrator.Api.Authentication;

/// <summary>Converts an <see cref="AdminSession"/> to and from the claims stored in the session cookie.</summary>
internal static class AdminSessionPrincipal
{
    public static ClaimsPrincipal Create(AdminSession session)
    {
        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, session.AdminId.ToString()),
                new Claim(ClaimTypes.Name, session.Username),
                new Claim(GatewayClaimTypes.AuthenticationMethod, GatewayClaimTypes.SessionMethod),
                new Claim(GatewayClaimTypes.SessionStamp, session.SessionStamp.ToString(CultureInfo.InvariantCulture)),
            ],
            GatewayAuthenticationDefaults.SessionScheme);

        return new ClaimsPrincipal(identity);
    }

    /// <summary>The session in <paramref name="principal"/>, or null when it is not a well-formed admin session.</summary>
    public static AdminSession? TryRead(ClaimsPrincipal? principal)
    {
        var adminId = principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        var username = principal?.FindFirstValue(ClaimTypes.Name);
        var stamp = principal?.FindFirstValue(GatewayClaimTypes.SessionStamp);

        if (!Guid.TryParse(adminId, out var id) || string.IsNullOrEmpty(username) || !long.TryParse(stamp, CultureInfo.InvariantCulture, out var sessionStamp))
            return null;

        return new AdminSession(id, username, sessionStamp);
    }

    /// <summary>For endpoints behind <see cref="GatewayAuthenticationDefaults.AdminSessionPolicy"/>, which guarantees a session.</summary>
    public static AdminSession Read(ClaimsPrincipal principal) =>
        TryRead(principal) ?? throw new InvalidOperationException("The request has no admin session.");

    /// <summary>Issues (or re-issues) the persistent, sliding session cookie.</summary>
    public static Task SignInAdminAsync(this HttpContext httpContext, AdminSession session) =>
        httpContext.SignInAsync(
            GatewayAuthenticationDefaults.SessionScheme,
            Create(session),
            new AuthenticationProperties { IsPersistent = true });
}
