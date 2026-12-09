using System.Net.Http.Headers;
using AiGatewayOrchestrator.Application.Models;

namespace AiGatewayOrchestrator.Infrastructure.Providers;

/// <summary>
/// The single place that decides how a request to the Anthropic API is authenticated, per
/// provider type:
/// <list type="bullet">
/// <item><c>anthropic-subscription</c>: credential <c>oauthAccessToken</c> as a Bearer token,
/// with the OAuth beta added to <c>anthropic-beta</c>.</item>
/// <item><c>anthropic-api-key</c>: credential <c>apiKey</c> in <c>x-api-key</c>; the OAuth beta
/// is removed from the client's betas because the API rejects it with a key.</item>
/// </list>
/// </summary>
internal static class AnthropicAuth
{
    public const string OAuthTokenKey = "oauthAccessToken";
    public const string ApiKeyKey = "apiKey";
    public const string OAuthBeta = "oauth-2025-04-20";

    public static void Apply(
        HttpRequestMessage request,
        string providerType,
        IReadOnlyDictionary<string, string>? credentials,
        IEnumerable<string> clientBetas)
    {
        var betas = SplitBetas(clientBetas);

        if (IsType(providerType, AnthropicProviderTypes.ApiKey))
        {
            request.Headers.TryAddWithoutValidation("x-api-key", RequireCredential(credentials, ApiKeyKey, "Anthropic API key"));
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

    /// <summary>The client's betas (each header value may itself be comma-joined), split and trimmed.</summary>
    internal static IEnumerable<string> SplitBetas(IEnumerable<string> clientBetas) =>
        clientBetas.SelectMany(value => value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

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
