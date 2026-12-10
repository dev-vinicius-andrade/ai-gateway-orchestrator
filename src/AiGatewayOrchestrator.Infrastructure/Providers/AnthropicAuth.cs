using System.Net.Http.Headers;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Infrastructure.Configuration;

namespace AiGatewayOrchestrator.Infrastructure.Providers;

/// <summary>
/// The single place that decides where a request to the Anthropic Messages API goes and how it
/// is authenticated, per provider type:
/// <list type="bullet">
/// <item><c>anthropic-subscription</c>: credential <c>oauthAccessToken</c> as a Bearer token,
/// with the OAuth beta added to <c>anthropic-beta</c>; always sent to the configured Anthropic
/// base URL (a <c>baseUrl</c> credential is ignored: subscription tokens only go to Anthropic).</item>
/// <item><c>anthropic-api-key</c>: credential <c>apiKey</c> in <c>x-api-key</c>; the OAuth beta
/// is removed from the client's betas because the API rejects it with a key. With an optional
/// <c>baseUrl</c> credential (an Anthropic-compatible third-party service) the request goes
/// there and the key is also sent as a Bearer token, because such services differ on which
/// header they read.</item>
/// </list>
/// </summary>
internal static class AnthropicAuth
{
    public const string OAuthTokenKey = "oauthAccessToken";
    public const string ApiKeyKey = "apiKey";
    public const string BaseUrlKey = "baseUrl";
    public const string OAuthBeta = "oauth-2025-04-20";

    /// <summary>
    /// The base URL this gateway's Anthropic requests go to: the <c>baseUrl</c> credential of an
    /// <c>anthropic-api-key</c> gateway, otherwise <see cref="AnthropicGatewayOptions.BaseUrl"/>.
    /// Throws <see cref="ProviderRequestException"/> (credential-free message) when that
    /// credential is not an absolute http(s) URL.
    /// </summary>
    public static string ResolveBaseUrl(
        AnthropicGatewayOptions options,
        string providerType,
        IReadOnlyDictionary<string, string>? credentials) =>
        HasCustomBaseUrl(providerType, credentials)
            ? EnsureAbsoluteUrl(credentials![BaseUrlKey])
            : options.ResolveBaseUrl();

    /// <summary>Absolute URL of <paramref name="relativePath"/> under <see cref="ResolveBaseUrl"/>.</summary>
    public static string Url(
        AnthropicGatewayOptions options,
        string providerType,
        IReadOnlyDictionary<string, string>? credentials,
        string relativePath) =>
        AnthropicGatewayOptions.Join(ResolveBaseUrl(options, providerType, credentials), relativePath);

    public static void Apply(
        HttpRequestMessage request,
        string providerType,
        IReadOnlyDictionary<string, string>? credentials,
        IEnumerable<string> clientBetas)
    {
        var betas = SplitBetas(clientBetas);

        if (IsType(providerType, AnthropicProviderTypes.ApiKey))
        {
            ApplyApiKey(request, RequireCredential(credentials, ApiKeyKey, "Anthropic API key"), HasCustomBaseUrl(providerType, credentials));
            AddBetas(request, betas.Where(beta => !IsOAuthBeta(beta)));
            return;
        }

        if (IsType(providerType, AnthropicProviderTypes.Subscription))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                RequireCredential(credentials, OAuthTokenKey, "Anthropic subscription"));
            AddBetas(request, betas.Append(OAuthBeta));
            return;
        }

        throw new ProviderRequestException($"Provider type '{providerType}' is not an Anthropic provider type");
    }

    /// <summary>
    /// Authenticates a request to a third-party Anthropic-compatible service: the key goes both
    /// in <c>x-api-key</c> and as a Bearer token, because such services differ on which one they read.
    /// </summary>
    public static void ApplyThirdPartyKey(HttpRequestMessage request, string apiKey)
    {
        request.Headers.TryAddWithoutValidation("x-api-key", apiKey);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
    }

    /// <summary>The client's betas (each header value may itself be comma-joined), split and trimmed.</summary>
    internal static IEnumerable<string> SplitBetas(IEnumerable<string> clientBetas) =>
        clientBetas.SelectMany(value => value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    // Anthropic itself reads only x-api-key; a custom base URL is a third-party service.
    private static void ApplyApiKey(HttpRequestMessage request, string apiKey, bool customBaseUrl)
    {
        if (customBaseUrl)
        {
            ApplyThirdPartyKey(request, apiKey);
            return;
        }

        request.Headers.TryAddWithoutValidation("x-api-key", apiKey);
    }

    private static bool HasCustomBaseUrl(string providerType, IReadOnlyDictionary<string, string>? credentials) =>
        IsType(providerType, AnthropicProviderTypes.ApiKey)
        && credentials?.TryGetValue(BaseUrlKey, out var baseUrl) is true
        && !string.IsNullOrWhiteSpace(baseUrl);

    private static string EnsureAbsoluteUrl(string baseUrl) =>
        Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? baseUrl.Trim()
            : throw new ProviderRequestException($"The '{BaseUrlKey}' credential of the Anthropic API key gateway is not an absolute http(s) URL");

    private static void AddBetas(HttpRequestMessage request, IEnumerable<string> betas)
    {
        var merged = string.Join(",", betas.Distinct(StringComparer.OrdinalIgnoreCase));
        if (merged.Length > 0)
            request.Headers.TryAddWithoutValidation("anthropic-beta", merged);
    }

    private static bool IsOAuthBeta(string beta) =>
        string.Equals(beta, OAuthBeta, StringComparison.OrdinalIgnoreCase);

    private static bool IsType(string providerType, string expected) =>
        string.Equals(providerType, expected, StringComparison.OrdinalIgnoreCase);

    private static string RequireCredential(IReadOnlyDictionary<string, string>? credentials, string key, string gatewayKind) =>
        credentials?.TryGetValue(key, out var value) is true && !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new ProviderRequestException($"Missing '{key}' credential for the {gatewayKind} gateway");
}
