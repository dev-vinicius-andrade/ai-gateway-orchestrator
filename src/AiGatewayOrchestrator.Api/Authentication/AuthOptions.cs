namespace AiGatewayOrchestrator.Api.Authentication;

/// <summary>Configuration section <c>Auth</c>.</summary>
public sealed class AuthOptions
{
    public const string SectionName = "Auth";
    public const string ApiKeyPath = SectionName + ":" + nameof(ApiKey);
    public const string ResetAdminPath = SectionName + ":" + nameof(ResetAdmin);
    public const int DefaultSessionDays = 7;

    /// <summary>
    /// Legacy shared key (<c>GATEWAY_API_KEY</c>), optional. While set it is accepted in <c>X-Api-Key</c>
    /// like a managed key, so existing installs keep working until it is removed.
    /// </summary>
    public string? ApiKey { get; set; }

    /// <summary>Sliding lifetime of the admin session cookie, in days.</summary>
    public int SessionDays { get; set; } = DefaultSessionDays;

    /// <summary>Recovery: when true, startup deletes every admin account so setup runs again. Remove after use.</summary>
    public bool ResetAdmin { get; set; }

    public bool HasLegacyApiKey => !string.IsNullOrWhiteSpace(ApiKey);

    public static AuthOptions Read(IConfiguration configuration) =>
        configuration.GetSection(SectionName).Get<AuthOptions>() ?? new AuthOptions();
}
