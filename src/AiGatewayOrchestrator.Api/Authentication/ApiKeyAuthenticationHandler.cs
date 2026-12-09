using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Api.Authentication;

/// <summary>
/// Authenticates a request when its <c>X-Api-Key</c> header equals the configured key
/// (constant-time comparison). Neither the provided nor the expected key is ever logged
/// or echoed: failure messages are fixed strings.
/// </summary>
internal sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<ApiKeyAuthenticationOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<ApiKeyAuthenticationOptions>(options, logger, encoder)
{
    private const string ClientName = "api-key-client";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var providedKeys = Request.Headers[ApiKeyAuthenticationDefaults.HeaderName];
        if (providedKeys.Count == 0)
            return Task.FromResult(AuthenticateResult.NoResult());

        if (providedKeys.Count != 1 || !KeysMatch(providedKeys[0], Options.ApiKey))
            return Task.FromResult(AuthenticateResult.Fail("Invalid API key."));

        return Task.FromResult(AuthenticateResult.Success(CreateTicket()));
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;

        await Response.WriteAsJsonAsync(
            new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Unauthorized",
                Detail = $"A valid {ApiKeyAuthenticationDefaults.HeaderName} header is required.",
            },
            Context.RequestAborted);
    }

    /// <summary>
    /// Compares SHA-256 digests of both keys with a fixed-time comparison: the digests always
    /// have the same length, so neither the content nor the length of the expected key leaks
    /// through an early exit.
    /// </summary>
    internal static bool KeysMatch(string? provided, string expected) =>
        provided is not null
        && CryptographicOperations.FixedTimeEquals(Digest(provided), Digest(expected));

    private static byte[] Digest(string key) => SHA256.HashData(Encoding.UTF8.GetBytes(key));

    private AuthenticationTicket CreateTicket()
    {
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, ClientName)], Scheme.Name);
        return new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name);
    }
}
