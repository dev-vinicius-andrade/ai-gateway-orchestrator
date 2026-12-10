using AiGatewayOrchestrator.Application.Models;

namespace AiGatewayOrchestrator.Application.Interfaces;

/// <summary>
/// Which provider types the server configuration allows (<c>Gateways:EnabledProviderTypes</c>).
/// Whether a single gateway is active combines this with its own switch: see
/// <see cref="GatewayActivityRule"/>.
/// </summary>
public interface IProviderTypePolicy
{
    /// <summary>True when gateways of <paramref name="providerType"/> may be used (case-insensitive).</summary>
    bool IsEnabled(string providerType);

    /// <summary>Every registered provider type with its flag, in a stable order
    /// (<c>anthropic-subscription</c>, <c>anthropic-api-key</c>, <c>api-key</c>, then any other alphabetically).</summary>
    IReadOnlyList<ProviderTypeSetting> All { get; }
}
