using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Domain.Interfaces;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Application.Configuration;

/// <summary>
/// Fails startup (with <c>ValidateOnStart</c>) when <c>Gateways:EnabledProviderTypes</c> names a
/// provider type no registered provider serves, listing the known types.
/// </summary>
public sealed class GatewaysOptionsValidator(IEnumerable<IGatewayProvider> providers) : IValidateOptions<GatewaysOptions>
{
    public ValidateOptionsResult Validate(string? name, GatewaysOptions options)
    {
        var knownTypes = ProviderTypePolicy.RegisteredTypes(providers);
        var unknownTypes = options.ParseEnabledProviderTypes()
            .Where(providerType => !knownTypes.Contains(providerType, StringComparer.OrdinalIgnoreCase))
            .ToList();

        return unknownTypes.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(DescribeUnknown(unknownTypes, knownTypes));
    }

    private static string DescribeUnknown(IReadOnlyList<string> unknownTypes, IReadOnlyList<string> knownTypes) =>
        $"{GatewaysOptions.SectionName}:EnabledProviderTypes names unknown provider type(s): {Quote(unknownTypes)}. "
        + $"Known provider types: {Quote(knownTypes)}.";

    private static string Quote(IEnumerable<string> providerTypes) =>
        string.Join(", ", providerTypes.Select(providerType => $"'{providerType}'"));
}
