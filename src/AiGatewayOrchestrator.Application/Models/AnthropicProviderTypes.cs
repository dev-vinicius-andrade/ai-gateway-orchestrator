namespace AiGatewayOrchestrator.Application.Models;

/// <summary>
/// Provider types that call the Anthropic Messages API. They differ only in how a request is
/// authenticated: a subscription OAuth token as a Bearer token (plus the OAuth beta), or an
/// Anthropic API key in <c>x-api-key</c>.
/// </summary>
public static class AnthropicProviderTypes
{
    public const string Subscription = "anthropic-subscription";
    public const string ApiKey = "anthropic-api-key";

    public static IReadOnlyList<string> All { get; } = [Subscription, ApiKey];

    public static bool IsAnthropic(string providerType) =>
        All.Contains(providerType, StringComparer.OrdinalIgnoreCase);

    public static bool IsSubscription(string providerType) =>
        string.Equals(providerType, Subscription, StringComparison.OrdinalIgnoreCase);
}
