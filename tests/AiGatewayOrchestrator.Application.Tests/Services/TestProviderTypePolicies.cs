using AiGatewayOrchestrator.Application.Configuration;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Domain.Interfaces;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Application.Tests.Services;

/// <summary>Builds the real <see cref="ProviderTypePolicy"/> for service tests.</summary>
internal static class TestProviderTypePolicies
{
    /// <param name="enabledProviderTypes">The <c>Gateways:EnabledProviderTypes</c> value; null enables every type.</param>
    public static ProviderTypePolicy Create(string? enabledProviderTypes = null, IEnumerable<IGatewayProvider>? providers = null) =>
        new(Options.Create(new GatewaysOptions { EnabledProviderTypes = enabledProviderTypes }), providers ?? []);
}
