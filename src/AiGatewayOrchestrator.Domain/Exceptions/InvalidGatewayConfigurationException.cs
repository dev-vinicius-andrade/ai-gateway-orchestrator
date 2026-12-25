namespace AiGatewayOrchestrator.Domain.Exceptions;

public sealed class InvalidGatewayConfigurationException(string reason) : DomainException(reason)
{
    public static InvalidGatewayConfigurationException Blank(string field) =>
        new($"Gateway configuration '{field}' must not be blank.");

    public static InvalidGatewayConfigurationException TooLong(string field, int maxLength) =>
        new($"Gateway configuration '{field}' must be at most {maxLength} characters.");

    public static InvalidGatewayConfigurationException TooManyFallbackModels(int max) =>
        new($"Gateway configuration 'fallbackModelIds' must list at most {max} models.");

    public static InvalidGatewayConfigurationException DuplicateFallbackModel(string modelId) =>
        new($"Gateway configuration 'fallbackModelIds' lists '{modelId}' more than once.");

    public static InvalidGatewayConfigurationException FallbackRepeatsPrimaryModel(string modelId) =>
        new($"Model '{modelId}' is the gateway's primary model and one of its fallback models; a model may appear only once.");

    public static InvalidGatewayConfigurationException TooManyModelMappings(int max) =>
        new($"Gateway configuration 'modelMappings' must list at most {max} mappings.");

    public static InvalidGatewayConfigurationException DuplicateModelMappingMatch(string match) =>
        new($"Gateway configuration 'modelMappings' matches '{match}' more than once.");

    public static InvalidGatewayConfigurationException ProviderTypeDisabled(string providerType) =>
        new($"Provider type '{providerType}' is disabled in the server configuration (Gateways:EnabledProviderTypes), so its gateways cannot be enabled.");

    public static InvalidGatewayConfigurationException NotCopyableAsAnthropicApiKey() =>
        new("Only api-key gateways can be copied as anthropic-api-key gateways.");

    public static InvalidGatewayConfigurationException MissingRequiredCredential(string key, string providerType) =>
        new($"Missing required credential '{key}' for provider type '{providerType}'.");

    /// <summary>Model listing needs these keys filled in; <paramref name="keys"/> holds names only, never values.</summary>
    public static InvalidGatewayConfigurationException MissingCredentialsForModelListing(IReadOnlyList<string> keys) =>
        new($"Fill in {JoinKeys(keys)} to list models.");

    public static InvalidGatewayConfigurationException ProviderTypeMismatch(Guid gatewayId, string gatewayProviderType, string requestedProviderType) =>
        new($"Gateway '{gatewayId}' is a '{gatewayProviderType}' gateway, not '{requestedProviderType}'.");

    // "a", "a and b", "a, b and c".
    private static string JoinKeys(IReadOnlyList<string> keys) =>
        keys.Count <= 1
            ? string.Join("", keys)
            : $"{string.Join(", ", keys.Take(keys.Count - 1))} and {keys[^1]}";
}
