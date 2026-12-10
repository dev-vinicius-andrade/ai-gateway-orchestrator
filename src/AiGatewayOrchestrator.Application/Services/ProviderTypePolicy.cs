using AiGatewayOrchestrator.Application.Configuration;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Application.Services;

/// <summary>
/// <see cref="IProviderTypePolicy"/> backed by <see cref="GatewaysOptions"/>: with no
/// <c>EnabledProviderTypes</c> every type is enabled, otherwise only the listed ones.
/// Unknown names never reach here: <see cref="GatewaysOptionsValidator"/> fails startup first.
/// </summary>
public sealed class ProviderTypePolicy(IOptions<GatewaysOptions> options, IEnumerable<IGatewayProvider> providers) : IProviderTypePolicy
{
    private static readonly string[] CanonicalOrder =
        [AnthropicProviderTypes.Subscription, AnthropicProviderTypes.ApiKey, ApiKeyProviderType.Name];

    private readonly IReadOnlyList<string> _enabledTypes = options.Value.ParseEnabledProviderTypes();

    public bool IsEnabled(string providerType) =>
        _enabledTypes.Count == 0 || _enabledTypes.Contains(providerType, StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<ProviderTypeSetting> All =>
        RegisteredTypes(providers)
            .Select(providerType => new ProviderTypeSetting(providerType, IsEnabled(providerType))
            {
                Credentials = CredentialSchemaOf(providers, providerType),
            })
            .ToList();

    /// <summary>The credential fields the provider handling <paramref name="providerType"/> declares; empty when none handles it.</summary>
    public static CredentialSchema CredentialSchemaOf(IEnumerable<IGatewayProvider> providers, string providerType) =>
        providers.FirstOrDefault(provider => provider.CanHandle(providerType)) is { } provider
            ? CredentialSchema.From(provider.CredentialFields)
            : CredentialSchema.Empty;

    /// <summary>Distinct, non-blank provider types of the registered providers, in the stable listing order.</summary>
    public static IReadOnlyList<string> RegisteredTypes(IEnumerable<IGatewayProvider> providers) =>
        providers
            .Select(provider => provider.ProviderType)
            .Where(providerType => !string.IsNullOrWhiteSpace(providerType))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(CanonicalRank)
            .ThenBy(providerType => providerType, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static int CanonicalRank(string providerType)
    {
        var index = Array.FindIndex(CanonicalOrder, known => string.Equals(known, providerType, StringComparison.OrdinalIgnoreCase));
        return index < 0 ? CanonicalOrder.Length : index;
    }
}
