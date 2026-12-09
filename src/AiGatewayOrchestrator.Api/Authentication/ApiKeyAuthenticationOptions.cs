using Microsoft.AspNetCore.Authentication;

namespace AiGatewayOrchestrator.Api.Authentication;

/// <summary>Configuration section <c>Auth</c>: the shared API key every <c>/api</c> caller must send.</summary>
public sealed class AuthOptions
{
    public const string SectionName = "Auth";
    public const string ApiKeyPath = SectionName + ":" + nameof(ApiKey);

    public string? ApiKey { get; set; }
}

internal static class ApiKeyAuthenticationDefaults
{
    public const string Scheme = "ApiKey";
    public const string HeaderName = "X-Api-Key";
}

internal sealed class ApiKeyAuthenticationOptions : AuthenticationSchemeOptions
{
    public string ApiKey { get; set; } = "";

    public override void Validate()
    {
        base.Validate();
        if (string.IsNullOrEmpty(ApiKey))
            throw new InvalidOperationException($"{AuthOptions.ApiKeyPath} must be set when API key authentication is enabled.");
    }
}
