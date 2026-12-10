namespace AiGatewayOrchestrator.Application.Configuration;

/// <summary>
/// Configuration section <c>Gateways</c>, read at startup.
/// </summary>
public sealed class GatewaysOptions
{
    public const string SectionName = "Gateways";

    /// <summary>
    /// Comma-separated provider types the server may use (e.g. <c>anthropic-api-key,api-key</c>);
    /// case-insensitive, whitespace around names ignored. Unset or empty enables every registered
    /// provider type. A name no registered provider serves fails startup.
    /// </summary>
    public string? EnabledProviderTypes { get; set; }

    /// <summary>The configured names, trimmed and de-duplicated; empty when every type is enabled.</summary>
    public IReadOnlyList<string> ParseEnabledProviderTypes() =>
        (EnabledProviderTypes ?? "")
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
}
