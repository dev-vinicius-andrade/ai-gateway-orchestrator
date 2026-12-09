using Microsoft.AspNetCore.Authorization;

namespace AiGatewayOrchestrator.Api.Authentication;

/// <summary>
/// Wires API key authentication through the standard authentication / authorization pipeline:
/// a custom scheme plus a fallback policy, so every endpoint requires the key unless it opts
/// out explicitly with <c>AllowAnonymous()</c> (e.g. <c>/healthz</c>).
/// </summary>
internal static class ApiKeyAuthenticationExtensions
{
    private const string MissingKeyMessage =
        $"{AuthOptions.ApiKeyPath} is not configured. Set it (for example with the environment variable " +
        "Auth__ApiKey) to the key clients must send in the X-Api-Key header. Only the Development " +
        "environment may run without it, and there the API is left unauthenticated.";

    public static WebApplicationBuilder AddApiKeyAuthentication(this WebApplicationBuilder builder)
    {
        var apiKey = ReadApiKey(builder.Configuration);
        if (apiKey is not null)
            return builder.AddEnforcedApiKeyAuthentication(apiKey);

        EnsureMayRunWithoutApiKey(builder.Environment);
        builder.Services.AddAuthentication();
        builder.Services.AddAuthorization();
        return builder;
    }

    /// <summary>Logs a single warning at startup when authentication is disabled (Development without a key).</summary>
    public static WebApplication WarnWhenApiKeyAuthenticationDisabled(this WebApplication app)
    {
        if (ReadApiKey(app.Configuration) is not null)
            return app;

        app.Logger.LogWarning(
            "{ConfigurationKey} is not configured: API key authentication is DISABLED because the environment is {Environment}. Every /api endpoint is open.",
            AuthOptions.ApiKeyPath,
            app.Environment.EnvironmentName);
        return app;
    }

    private static WebApplicationBuilder AddEnforcedApiKeyAuthentication(this WebApplicationBuilder builder, string apiKey)
    {
        builder.Services
            .AddAuthentication(ApiKeyAuthenticationDefaults.Scheme)
            .AddScheme<ApiKeyAuthenticationOptions, ApiKeyAuthenticationHandler>(
                ApiKeyAuthenticationDefaults.Scheme,
                options => options.ApiKey = apiKey);

        builder.Services.AddAuthorization(options =>
            options.FallbackPolicy = new AuthorizationPolicyBuilder(ApiKeyAuthenticationDefaults.Scheme)
                .RequireAuthenticatedUser()
                .Build());

        return builder;
    }

    private static string? ReadApiKey(IConfiguration configuration)
    {
        var apiKey = configuration.GetSection(AuthOptions.SectionName).Get<AuthOptions>()?.ApiKey;
        return string.IsNullOrWhiteSpace(apiKey) ? null : apiKey;
    }

    private static void EnsureMayRunWithoutApiKey(IHostEnvironment environment)
    {
        if (!environment.IsDevelopment())
            throw new InvalidOperationException(MissingKeyMessage);
    }
}
