using Microsoft.AspNetCore.Mvc;

namespace AiGatewayOrchestrator.Api.Authentication;

/// <summary>Writes the ProblemDetails bodies of authentication, authorization and rate-limit failures.</summary>
internal static class AuthProblemResponses
{
    public const string SignInRequired = "Sign in or send a valid X-Api-Key header.";
    public const string SessionRequired = "This endpoint needs a signed-in admin session; API keys cannot manage API keys or the admin account.";
    public const string TooManyAttempts = "Too many attempts. Wait a minute and try again.";

    public static Task WriteAsync(HttpContext httpContext, int status, string title, string detail)
    {
        httpContext.Response.StatusCode = status;
        return httpContext.Response.WriteAsJsonAsync(
            new ProblemDetails { Status = status, Title = title, Detail = detail },
            httpContext.RequestAborted);
    }
}
