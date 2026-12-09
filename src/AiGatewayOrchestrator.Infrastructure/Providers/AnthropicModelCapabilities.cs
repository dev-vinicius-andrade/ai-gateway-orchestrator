namespace AiGatewayOrchestrator.Infrastructure.Providers;

/// <summary>Capability rules for Anthropic model ids, shared by the static and fetched catalogs.</summary>
internal static class AnthropicModelCapabilities
{
    /// <summary>Ultra mode is offered on the Opus and Fable families only.</summary>
    public static bool SupportsUltraMode(string modelId) =>
        modelId.Contains("opus", StringComparison.OrdinalIgnoreCase)
        || modelId.Contains("fable", StringComparison.OrdinalIgnoreCase);
}
