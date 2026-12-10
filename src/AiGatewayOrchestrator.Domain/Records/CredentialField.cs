namespace AiGatewayOrchestrator.Domain.Records;

/// <summary>
/// One credential a provider type reads, as the gateway form shows it: the map
/// <paramref name="Key"/>, whether it must be filled in, whether its value is a secret (never
/// shown again once saved), a sample value and a one-line explanation.
/// </summary>
public sealed record CredentialField(string Key, bool Required, bool Secret, string Example, string Description);
