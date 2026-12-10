namespace AiGatewayOrchestrator.Application.Models;

/// <summary>A registered provider type and whether the server configuration enables it.</summary>
public sealed record ProviderTypeSetting(string ProviderType, bool Enabled);
