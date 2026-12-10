using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Application.Models;

/// <summary>A registered provider type, whether the server configuration enables it, and the credentials it reads.</summary>
public sealed record ProviderTypeSetting(string ProviderType, bool Enabled)
{
    public CredentialSchema Credentials { get; init; } = CredentialSchema.Empty;
}
