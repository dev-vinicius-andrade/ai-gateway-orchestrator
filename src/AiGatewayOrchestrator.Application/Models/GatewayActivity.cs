using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Domain.Entities;

namespace AiGatewayOrchestrator.Application.Models;

/// <summary>Whether a gateway takes part in routing, the Messages relay and the status probe, and if not, why.</summary>
public enum GatewayActivity
{
    Active,

    /// <summary>The gateway's own switch is off.</summary>
    TurnedOff,

    /// <summary>The server configuration disables the gateway's provider type (reported first when both apply).</summary>
    ProviderTypeDisabled,
}

/// <summary>
/// The one place that decides whether a gateway is active: its own switch is on and its provider
/// type is enabled in the server configuration.
/// </summary>
public static class GatewayActivityRule
{
    public static GatewayActivity ActivityOf(this IProviderTypePolicy policy, GatewayConfiguration gateway)
    {
        if (!policy.IsEnabled(gateway.ProviderType))
            return GatewayActivity.ProviderTypeDisabled;

        return gateway.Enabled ? GatewayActivity.Active : GatewayActivity.TurnedOff;
    }

    public static bool IsActive(this IProviderTypePolicy policy, GatewayConfiguration gateway) =>
        policy.ActivityOf(gateway) == GatewayActivity.Active;
}
