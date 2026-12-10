using Microsoft.AspNetCore.Authentication;

namespace AiGatewayOrchestrator.Api.Authentication;

internal static class ApiKeyAuthenticationDefaults
{
    public const string Scheme = "ApiKey";
    public const string HeaderName = "X-Api-Key";
}

internal sealed class ApiKeyAuthenticationOptions : AuthenticationSchemeOptions
{
    /// <summary>The legacy <c>Auth:ApiKey</c>; null when it is not configured.</summary>
    public string? LegacyApiKey { get; set; }
}
