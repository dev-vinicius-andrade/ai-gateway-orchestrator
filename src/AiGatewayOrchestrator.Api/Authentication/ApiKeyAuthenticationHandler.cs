using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using AiGatewayOrchestrator.Application.Interfaces;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Api.Authentication;

/// <summary>
/// Authenticates a request whose <c>X-Api-Key</c> header is an active managed key (looked up by its
/// SHA-256 hash) or, while configured, the legacy <c>Auth:ApiKey</c> (constant-time comparison).
/// Neither the provided nor any expected key is ever logged or echoed: failure messages are fixed strings.
/// </summary>
internal sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<ApiKeyAuthenticationOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IApiKeyApplicationService apiKeys)
    : AuthenticationHandler<ApiKeyAuthenticationOptions>(options, logger, encoder)
{
    private const string LegacyClientName = "legacy-api-key";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var providedKeys = Request.Headers[ApiKeyAuthenticationDefaults.HeaderName];
        if (providedKeys.Count == 0)
            return AuthenticateResult.NoResult();
        if (providedKeys.Count != 1)
            return AuthenticateResult.Fail("Invalid API key.");

        var providedKey = providedKeys[0] ?? "";
        if (Options.LegacyApiKey is { } legacyKey && KeysMatch(providedKey, legacyKey))
            return AuthenticateResult.Success(CreateTicket(LegacyClientName, apiKeyId: null));

        var identity = await apiKeys.AuthenticateAsync(providedKey, Context.RequestAborted);
        return identity is null
            ? AuthenticateResult.Fail("Invalid API key.")
            : AuthenticateResult.Success(CreateTicket(identity.Name, identity.Id));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        AuthProblemResponses.WriteAsync(
            Context,
            StatusCodes.Status401Unauthorized,
            "Unauthorized",
            $"A valid {ApiKeyAuthenticationDefaults.HeaderName} header is required.");

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        AuthProblemResponses.WriteAsync(Context, StatusCodes.Status403Forbidden, "Forbidden", AuthProblemResponses.SessionRequired);

    /// <summary>
    /// Compares SHA-256 digests of both keys with a fixed-time comparison: the digests always
    /// have the same length, so neither the content nor the length of the expected key leaks
    /// through an early exit.
    /// </summary>
    internal static bool KeysMatch(string? provided, string expected) =>
        provided is not null
        && CryptographicOperations.FixedTimeEquals(Digest(provided), Digest(expected));

    private static byte[] Digest(string key) => SHA256.HashData(Encoding.UTF8.GetBytes(key));

    private AuthenticationTicket CreateTicket(string clientName, Guid? apiKeyId)
    {
        List<Claim> claims =
        [
            new(ClaimTypes.Name, clientName),
            new(GatewayClaimTypes.AuthenticationMethod, GatewayClaimTypes.ApiKeyMethod),
            .. apiKeyId is { } id ? [new Claim(GatewayClaimTypes.ApiKeyId, id.ToString())] : Array.Empty<Claim>(),
        ];
        var identity = new ClaimsIdentity(claims, Scheme.Name);
        return new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name);
    }
}
