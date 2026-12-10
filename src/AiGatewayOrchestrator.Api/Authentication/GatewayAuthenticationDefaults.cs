namespace AiGatewayOrchestrator.Api.Authentication;

internal static class GatewayAuthenticationDefaults
{
    /// <summary>Policy scheme: <c>X-Api-Key</c> header present -> API key scheme, otherwise the session cookie.</summary>
    public const string SelectorScheme = "ApiKeyOrSession";

    public const string SessionScheme = "Session";
    public const string SessionCookieName = "aigw_session";

    /// <summary>Authorization policy of endpoints only a signed-in admin may call (key management, account).</summary>
    public const string AdminSessionPolicy = "AdminSession";

    /// <summary>Rate limiter policy of the credential endpoints (sign-in, setup).</summary>
    public const string CredentialAttemptsRateLimit = "credential-attempts";
    public const int CredentialAttemptsPerMinute = 10;
}

internal static class GatewayClaimTypes
{
    /// <summary>How the request authenticated: <see cref="SessionMethod"/> or <see cref="ApiKeyMethod"/>.</summary>
    public const string AuthenticationMethod = "aigw:auth";
    public const string SessionStamp = "aigw:session_stamp";
    public const string ApiKeyId = "aigw:api_key_id";

    public const string SessionMethod = "session";
    public const string ApiKeyMethod = "api-key";
}
