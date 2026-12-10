using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;

namespace AiGatewayOrchestrator.Api.Authentication;

/// <summary>
/// Wires authentication through the standard pipeline: a policy scheme picks the API key scheme
/// when the request carries <c>X-Api-Key</c> and the session cookie otherwise; the fallback policy
/// requires either, so every endpoint is protected unless it opts out with <c>AllowAnonymous</c>.
/// Authentication is always enforced: first-run setup is the way in.
/// </summary>
internal static class GatewayAuthenticationExtensions
{
    public static WebApplicationBuilder AddGatewayAuthentication(this WebApplicationBuilder builder)
    {
        var authOptions = AuthOptions.Read(builder.Configuration);

        builder.Services.AddOptions<AuthOptions>()
            .Bind(builder.Configuration.GetSection(AuthOptions.SectionName))
            .Validate(options => options.SessionDays >= 1, $"{AuthOptions.SectionName}:SessionDays must be at least 1.")
            .ValidateOnStart();
        builder.Services.AddScoped<AdminSessionCookieEvents>();

        builder.Services
            .AddAuthentication(GatewayAuthenticationDefaults.SelectorScheme)
            .AddPolicyScheme(GatewayAuthenticationDefaults.SelectorScheme, displayName: null, options =>
                options.ForwardDefaultSelector = SelectScheme)
            .AddScheme<ApiKeyAuthenticationOptions, ApiKeyAuthenticationHandler>(
                ApiKeyAuthenticationDefaults.Scheme,
                options => options.LegacyApiKey = authOptions.HasLegacyApiKey ? authOptions.ApiKey : null)
            .AddCookie(GatewayAuthenticationDefaults.SessionScheme, options => ConfigureSessionCookie(options, authOptions.SessionDays));

        builder.Services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder(GatewayAuthenticationDefaults.SelectorScheme)
                .RequireAuthenticatedUser()
                .Build())
            .AddPolicy(GatewayAuthenticationDefaults.AdminSessionPolicy, policy => policy
                .AddAuthenticationSchemes(GatewayAuthenticationDefaults.SelectorScheme)
                .RequireAuthenticatedUser()
                .RequireClaim(GatewayClaimTypes.AuthenticationMethod, GatewayClaimTypes.SessionMethod));

        builder.Services.AddRateLimiter(ConfigureCredentialRateLimit);
        return builder;
    }

    /// <summary>Logs a warning at startup while the legacy shared key is still configured (never the key itself).</summary>
    public static WebApplication WarnWhenLegacyApiKeyConfigured(this WebApplication app)
    {
        if (!AuthOptions.Read(app.Configuration).HasLegacyApiKey)
            return app;

        app.Logger.LogWarning(
            "{ConfigurationKey} (GATEWAY_API_KEY) is set and is accepted as an API key. Create a managed API key on the Keys page, switch your clients to it, then remove the variable.",
            AuthOptions.ApiKeyPath);
        return app;
    }

    private static string SelectScheme(HttpContext context) =>
        context.Request.Headers.ContainsKey(ApiKeyAuthenticationDefaults.HeaderName)
            ? ApiKeyAuthenticationDefaults.Scheme
            : GatewayAuthenticationDefaults.SessionScheme;

    private static void ConfigureSessionCookie(CookieAuthenticationOptions options, int sessionDays)
    {
        options.Cookie.Name = GatewayAuthenticationDefaults.SessionCookieName;
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.Cookie.Path = "/";
        options.Cookie.IsEssential = true;
        options.ExpireTimeSpan = TimeSpan.FromDays(sessionDays);
        options.SlidingExpiration = true;
        options.EventsType = typeof(AdminSessionCookieEvents);
    }

    // Partitioned by the connection's remote address: no forwarded-headers middleware is configured,
    // so X-Forwarded-For is not trusted (behind the bundled nginx every client shares one partition).
    private static void ConfigureCredentialRateLimit(RateLimiterOptions options)
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.OnRejected = (context, _) => AuthProblemResponses.WriteAsync(
            context.HttpContext, StatusCodes.Status429TooManyRequests, "Too Many Requests", AuthProblemResponses.TooManyAttempts).AsValueTask();
        options.AddPolicy(GatewayAuthenticationDefaults.CredentialAttemptsRateLimit, context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = GatewayAuthenticationDefaults.CredentialAttemptsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
    }

    private static ValueTask AsValueTask(this Task task) => new(task);
}
